using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Gives the frontend visibility into every league-mate's squad, not just the user's own
/// (MarketValueSnapshotJob already owns that - see its notes). Full-refresh per (league,
/// manager) each run, same pattern as MarketScanResult - the per-manager work, including the
/// one-time 92-day market value backfill for newly-seen players, lives in ManagerSquadSyncService,
/// which TransferFollowUpService also uses right after a transfer. Managers who left the league are
/// removed from squads and table - Kickbase sells their players again.
///
/// Holds LeagueDataLock for the whole run, so a follow-up after a transfer never writes the same
/// squad rows at the same time.
/// </summary>
[JobInfo("Kader der Mitspieler", "Lädt die Kader der anderen Manager.", MissedRun = MissedRun.SameDay)]
[DisallowConcurrentExecution]
public class LeagueSquadSyncJob(
    KickbaseApiClient kickbaseApiClient,
    ManagerSquadSyncService squadSync,
    LeagueDataLock dataLock,
    AppDbContext dbContext,
    ILogger<LeagueSquadSyncJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        await dataLock.WriteLock.WaitAsync(ct);
        try
        {
            await SyncAsync(ct);
        }
        finally
        {
            dataLock.WriteLock.Release();
        }
    }

    private async Task SyncAsync(CancellationToken ct)
    {
        // Kader der App-Benutzer pflegen MarketValueSnapshotJob/OwnSquadSyncJob, hier nur die übrigen.
        var members = await dbContext.SyncMembersAsync(ct);
        var appUsersByLeague = members.GroupBy(m => m.League.Id).ToDictionary(g => g.Key, g => g.Select(m => m.UserId).ToHashSet());
        var activeLeagues = members.OnePerLeague();
        var teamNamesByCompetition = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        var managersProcessed = 0;
        var playersBackfilled = 0;

        foreach (var member in activeLeagues)
        {
            var league = member.League;
            using var account = KickbaseAccountContext.Use(member.UserId);
            IReadOnlyList<(string UserId, string Name)> managers;
            try
            {
                var ranking = await kickbaseApiClient.GetRankingAsync(league.Id, ct);
                managers = ranking.Users.Select(u => (u.UserId, u.Name)).ToList();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Liga-Kader-Sync: Ranking für {LeagueName} konnte nicht geladen werden.", league.Name);
                continue;
            }

            // Fehlt das Mitglied selbst, ist die Rangliste unvollständig - dann lieber nichts löschen.
            if (managers.Any(m => m.UserId == member.UserId))
            {
                var removed = await dbContext.RemoveDepartedManagersAsync(
                    league.Id, [.. managers.Select(m => m.UserId), .. appUsersByLeague[league.Id]], ct);
                if (removed > 0)
                {
                    logger.LogInformation("Liga-Kader-Sync: {Count} Kaderplätze ausgetretener Manager in {LeagueName} entfernt.", removed, league.Name);
                }
            }

            if (!teamNamesByCompetition.TryGetValue(league.CompetitionId, out var teamNames))
            {
                teamNames = await squadSync.LoadTeamNamesAsync(league.CompetitionId, ct);
                teamNamesByCompetition[league.CompetitionId] = teamNames;
            }

            foreach (var (managerId, managerName) in managers)
            {
                if (appUsersByLeague[league.Id].Contains(managerId))
                {
                    continue; // Kader eines App-Benutzers: siehe MarketValueSnapshotJob, bleibt unangetastet
                }

                try
                {
                    playersBackfilled += await squadSync.SyncAsync(league, managerId, managerName, teamNames, ct);
                    managersProcessed++;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Liga-Kader-Sync: Kader von {ManagerName} in {LeagueName} konnte nicht geladen werden.", managerName, league.Name);
                }
            }
        }

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Liga-Kader-Sync fertig: {LeagueCount} Ligen, {ManagerCount} fremde Käder synchronisiert, {BackfillCount} Spieler mit Historie befüllt.",
            activeLeagues.Count, managersProcessed, playersBackfilled);
    }
}
