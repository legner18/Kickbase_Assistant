using System.Collections.Concurrent;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Marktwert-Verlauf der letzten 92 Tage für die Detailseiten. Täglich gespeichert werden nur die
/// Spieler aus den Kadern der App-Benutzer; für alle anderen (fremde Kader, Transfermarkt) holt der
/// Dienst den Verlauf direkt bei Kickbase und merkt ihn sich eine Stunde - Kickbase ändert die
/// Marktwerte nur einmal am Tag. Klappt das nicht, nimmt er die gespeicherten Werte.
/// </summary>
public class MarketValueHistoryService(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    IMemoryCache cache,
    ILogger<MarketValueHistoryService> logger)
{
    public const int Days = 92;
    private const int MaxParallelRequests = 4;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

    public async Task<IReadOnlyList<MarketValuePoint>> GetAsync(string competitionId, string playerId, CancellationToken ct) =>
        (await GetManyAsync(competitionId, [playerId], ct)).GetValueOrDefault(playerId) ?? [];

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MarketValuePoint>>> GetManyAsync(
        string competitionId, IReadOnlyCollection<string> playerIds, CancellationToken ct)
    {
        var result = new ConcurrentDictionary<string, IReadOnlyList<MarketValuePoint>>();
        await Parallel.ForEachAsync(
            playerIds.Distinct(),
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelRequests, CancellationToken = ct },
            async (playerId, token) =>
            {
                var history = await FetchAsync(competitionId, playerId, token);
                if (history.Count > 0)
                {
                    result[playerId] = history;
                }
            });

        // Rückfall auf die gespeicherten Werte - bewusst erst nach den parallelen Abrufen, der
        // DbContext verträgt keine gleichzeitigen Abfragen.
        var missing = playerIds.Where(id => !result.ContainsKey(id)).Distinct().ToList();
        if (missing.Count > 0)
        {
            var since = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-Days);
            var stored = await dbContext.MarketValueSnapshots
                .Where(s => missing.Contains(s.PlayerId) && s.Date >= since)
                .OrderBy(s => s.Date)
                .Select(s => new { s.PlayerId, s.Date, s.MarketValue })
                .ToListAsync(ct);
            foreach (var group in stored.GroupBy(s => s.PlayerId))
            {
                result[group.Key] = group.Select(s => new MarketValuePoint(s.Date, s.MarketValue)).ToList();
            }
        }

        return result;
    }

    private async Task<IReadOnlyList<MarketValuePoint>> FetchAsync(string competitionId, string playerId, CancellationToken ct)
    {
        var key = $"market-value-history:{competitionId}:{playerId}";
        if (cache.TryGetValue(key, out IReadOnlyList<MarketValuePoint>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var epoch = DateOnly.FromDateTime(DateTime.UnixEpoch);
            var points = await kickbaseApiClient.GetMarketValueHistoryAsync(competitionId, playerId, Days, ct);
            var history = points
                .OrderBy(p => p.DayIndex)
                .Select(p => new MarketValuePoint(epoch.AddDays((int)p.DayIndex), (int)p.MarketValue))
                .ToList();
            if (history.Count > 0)
            {
                cache.Set(key, (IReadOnlyList<MarketValuePoint>)history, CacheDuration);
            }

            return history;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Marktwert-Verlauf für Spieler {PlayerId} konnte nicht bei Kickbase geladen werden.", playerId);
            return [];
        }
    }
}
