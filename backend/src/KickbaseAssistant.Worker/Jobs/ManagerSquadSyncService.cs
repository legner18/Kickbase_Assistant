using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Kader eines Managers, der die App nicht nutzt, aus Kickbase übernehmen: für LeagueSquadSyncJob
/// (alle fremden Kader) und gleich nach einem Transfer (TransferFollowUpService, nur die Beteiligten).
/// Vollabgleich je Manager wie bei MarketScanResult: alte Zuordnungen raus, aktuelle rein, Spieler
/// anlegen bzw. Verein, Marktwert und Punkte aktualisieren. Speichert nicht selbst - das macht der
/// Aufrufer nach allen Managern.
///
/// Für einen noch nie gesehenen Spieler wird einmalig die 92-Tage-Marktwerthistorie nachgetragen,
/// damit er von Anfang an eine echte Kurve hat. Das ist kein laufendes Abo: täglich frische Snapshots
/// bekommen nur Spieler aus den Kadern der App-Benutzer (MarketValueSnapshotJob).
/// </summary>
public class ManagerSquadSyncService(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    ILogger<ManagerSquadSyncService> logger)
{
    private const int MarketValueTimeframeDays = 92;

    /// <param name="teamNames">
    /// Vereinsnamen je Verein-Id. Ohne (null) wird die Tabelle nur geladen, wenn ein Spieler noch
    /// keinen Vereinsnamen hat oder den Verein gewechselt hat.
    /// </param>
    /// <returns>Zahl der Spieler, deren Marktwerthistorie nachgetragen wurde.</returns>
    public async Task<int> SyncAsync(
        League league, string managerId, string managerName, IReadOnlyDictionary<string, string>? teamNames, CancellationToken ct)
    {
        // Erst die Kickbase-Aufrufe, dann die DB: schlägt ein Aufruf fehl, bleibt nichts halb geändert.
        var squad = await kickbaseApiClient.GetManagerSquadAsync(league.Id, managerId, ct);
        teamNames ??= await LoadTeamNamesIfNeededAsync(league.CompetitionId, squad, ct);
        var competitionId = int.TryParse(league.CompetitionId, out var parsed) ? parsed : 0;
        var backfilled = 0;

        var oldMemberships = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == league.Id && m.ManagerId == managerId)
            .ToListAsync(ct);
        dbContext.SquadMemberships.RemoveRange(oldMemberships);

        foreach (var remotePlayer in squad)
        {
            dbContext.SquadMemberships.Add(new SquadMembership
            {
                LeagueId = league.Id,
                ManagerId = managerId,
                ManagerName = managerName,
                PlayerId = remotePlayer.PlayerId,
            });

            var player = await dbContext.Players.FindAsync([remotePlayer.PlayerId], ct);
            if (player is null)
            {
                player = new Player
                {
                    Id = remotePlayer.PlayerId,
                    Name = remotePlayer.PlayerName,
                    TeamId = remotePlayer.TeamId,
                    Position = remotePlayer.Position,
                    CompetitionId = competitionId,
                };
                dbContext.Players.Add(player);
            }

            player.Name = remotePlayer.PlayerName;
            player.TeamId = remotePlayer.TeamId;
            player.TeamName = teamNames.TryGetValue(remotePlayer.TeamId, out var teamName) ? teamName : player.TeamName;
            player.Position = remotePlayer.Position;
            player.MarketValue = remotePlayer.MarketValue;
            player.TotalPoints = remotePlayer.TotalPoints;
            player.AveragePoints = remotePlayer.AveragePoints;
            player.CompetitionId = competitionId;
            player.LastSeenAt = DateTimeOffset.UtcNow;

            var hasHistory = await dbContext.MarketValueSnapshots.AnyAsync(s => s.PlayerId == remotePlayer.PlayerId, ct);
            if (!hasHistory)
            {
                await BackfillHistoryAsync(league.CompetitionId, remotePlayer.PlayerId, ct);
                backfilled++;
            }
        }

        return backfilled;
    }

    /// <summary>Vereinsnamen der Competition; scheitert der Aufruf, bleiben die Namen unverändert (leer).</summary>
    public async Task<IReadOnlyDictionary<string, string>> LoadTeamNamesAsync(string competitionId, CancellationToken ct)
    {
        try
        {
            var table = await kickbaseApiClient.GetCompetitionTableAsync(competitionId, ct);
            return table.ToDictionary(t => t.Id, t => t.Name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Liga-Kader-Sync: Tabelle für Competition {CompetitionId} konnte nicht geladen werden.", competitionId);
            return new Dictionary<string, string>();
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> LoadTeamNamesIfNeededAsync(
        string competitionId, IReadOnlyList<KickbaseManagerSquadPlayerDto> squad, CancellationToken ct)
    {
        var squadIds = squad.Select(p => p.PlayerId).ToList();
        var knownTeamIds = await dbContext.Players
            .Where(p => squadIds.Contains(p.Id) && p.TeamName != null)
            .Select(p => new { p.Id, p.TeamId })
            .ToDictionaryAsync(p => p.Id, p => p.TeamId, ct);

        var needsTeamNames = squad.Any(p => !knownTeamIds.TryGetValue(p.PlayerId, out var teamId) || teamId != p.TeamId);
        return needsTeamNames ? await LoadTeamNamesAsync(competitionId, ct) : new Dictionary<string, string>();
    }

    private async Task BackfillHistoryAsync(string competitionId, string playerId, CancellationToken ct)
    {
        try
        {
            var history = await kickbaseApiClient.GetMarketValueHistoryAsync(competitionId, playerId, MarketValueTimeframeDays, ct);
            var epoch = DateOnly.FromDateTime(DateTime.UnixEpoch);
            double? previousValue = null;

            foreach (var point in history.OrderBy(p => p.DayIndex))
            {
                var date = epoch.AddDays((int)point.DayIndex);
                dbContext.MarketValueSnapshots.Add(new MarketValueSnapshot
                {
                    PlayerId = playerId,
                    Date = date,
                    MarketValue = (int)point.MarketValue,
                    MarketValueChange = (int)(point.MarketValue - (previousValue ?? point.MarketValue)),
                });
                previousValue = point.MarketValue;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Liga-Kader-Sync: Marktwert-Historie für Spieler {PlayerId} konnte nicht befüllt werden.", playerId);
        }
    }
}
