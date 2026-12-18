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
/// Dienst den Verlauf direkt bei Kickbase und merkt ihn sich (<see cref="CacheDuration"/>) - Kickbase
/// ändert die Marktwerte nur einmal am Tag, gegen 22 Uhr. Klappt der Abruf nicht, nimmt er die
/// gespeicherten Werte.
/// </summary>
public class MarketValueHistoryService(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    IMemoryCache cache,
    ILogger<MarketValueHistoryService> logger)
{
    public const int Days = 92;
    private const int MaxParallelRequests = 4;
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    /// <summary>Um 22 Uhr beginnt das Marktwert-Update, bis 22:45 ist es durch (wie MarketValueSnapshotJob).</summary>
    private static readonly TimeSpan UpdateStart = TimeSpan.FromHours(22);
    private static readonly TimeSpan UpdateEnd = new(22, 45, 0);

    /// <summary>Falls Kickbase einmal später dran ist, bleibt der alte Stand nicht bis zum nächsten Abend.</summary>
    private static readonly TimeSpan MaxCacheDuration = TimeSpan.FromHours(6);

    private volatile bool kickbaseUnavailable;

    /// <summary>
    /// Kickbase war bei einem Abruf nicht erreichbar (<see cref="KickbaseApiClient.IsUnavailable"/>). Der
    /// Dienst gilt nur für eine Anfrage der App und fragt dann nicht weiter - sonst summierte sich das
    /// Zeitlimit über alle Spieler eines Managers.
    /// </summary>
    public bool KickbaseUnavailable => kickbaseUnavailable;

    public async Task<IReadOnlyList<MarketValuePoint>> GetAsync(string competitionId, string playerId, CancellationToken ct) =>
        (await GetManyAsync(competitionId, [playerId], ct)).GetValueOrDefault(playerId) ?? [];

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MarketValuePoint>>> GetManyAsync(
        string competitionId, IReadOnlyCollection<string> playerIds, CancellationToken ct)
    {
        var result = await FetchManyAsync(competitionId, playerIds, ct);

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

    /// <summary>Bis zum nächsten Update, höchstens sechs Stunden; solange es läuft, nur kurz.</summary>
    internal static TimeSpan CacheDuration(DateTimeOffset now)
    {
        var time = TimeZoneInfo.ConvertTime(now, GermanyTimeZone).TimeOfDay;
        if (time >= UpdateStart && time < UpdateEnd)
        {
            return TimeSpan.FromMinutes(5);
        }

        var untilUpdate = time < UpdateStart ? UpdateStart - time : UpdateStart + TimeSpan.FromDays(1) - time;
        return untilUpdate < MaxCacheDuration ? untilUpdate : MaxCacheDuration;
    }

    /// <summary>Verläufe von Kickbase oder aus dem Cache; was nicht zu bekommen war, fehlt.</summary>
    internal async Task<ConcurrentDictionary<string, IReadOnlyList<MarketValuePoint>>> FetchManyAsync(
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
        return result;
    }

    private async Task<IReadOnlyList<MarketValuePoint>> FetchAsync(string competitionId, string playerId, CancellationToken ct)
    {
        var key = $"market-value-history:{competitionId}:{playerId}";
        if (cache.TryGetValue(key, out IReadOnlyList<MarketValuePoint>? cached) && cached is not null)
        {
            return cached;
        }

        if (kickbaseUnavailable)
        {
            return [];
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
                cache.Set(key, (IReadOnlyList<MarketValuePoint>)history, CacheDuration(DateTimeOffset.UtcNow));
            }

            return history;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (KickbaseApiClient.IsUnavailable(ex))
            {
                kickbaseUnavailable = true;
            }

            logger.LogWarning(ex, "Marktwert-Verlauf für Spieler {PlayerId} konnte nicht bei Kickbase geladen werden.", playerId);
            return [];
        }
    }
}
