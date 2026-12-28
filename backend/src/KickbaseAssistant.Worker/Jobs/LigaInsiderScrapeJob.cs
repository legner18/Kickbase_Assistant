using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Startelf-Wahrscheinlichkeit und Aufstellungs-Wächter (Phase 4). Je Lauf einmal LigaInsiders Seite
/// der Verletzten und Gesperrten, danach nacheinander (1 s Pause) die voraussichtliche Aufstellung
/// jedes Vereins aus der Liga-Tabelle der Competitions mit eigenen Kaderspielern. Für jeden
/// Kickbase-Spieler dieser Vereine (in den letzten 10 Tagen gesehen) entsteht eine LineupPrediction,
/// alle mit demselben ScrapedAt. Einstufung, Meldungen und Verkaufs-Alarme stehen im
/// StartingChanceService, den auch der LigaInsiderNewsJob für die offizielle Startelf nutzt.
///
/// Teilen sich zwei Spieler eines Vereins den Nachnamen, holt der Lauf vorher ihre Vornamen
/// (PlayerFirstNameService), sonst wären sie nicht zuzuordnen.
///
/// Vereine, deren offizielle Aufstellung in den letzten 4 Stunden übernommen wurde, bleiben aus: die
/// Vereinsseite zeigt dann womöglich noch die Vorschau. Fehlt die Seite der Verletzten, geht es ohne
/// sie weiter. Prognosen älter als 30 Tage werden am Ende gelöscht.
/// </summary>
[JobInfo("Aufstellungen von LigaInsider", "Liest die voraussichtlichen Aufstellungen und warnt bei Änderungen im eigenen Kader.", MissedRun = MissedRun.SameDay)]
[DisallowConcurrentExecution]
public class LigaInsiderScrapeJob(
    KickbaseApiClient kickbaseApiClient,
    StartingChanceService startingChanceService,
    PlayerFirstNameService playerFirstNameService,
    AppDbContext dbContext,
    ILogger<LigaInsiderScrapeJob> logger) : IJob
{
    /// <summary>Pause zwischen zwei Seitenabrufen bei LigaInsider.</summary>
    private static readonly TimeSpan RequestPause = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <summary>
    /// So lange gilt eine offizielle Aufstellung vor der Vorschau: von etwa einer Stunde vor dem Anpfiff
    /// bis nach dem Spiel (z. B. Aufstellung 17:30 fürs 18:30-Spiel, regulärer Lauf um 18 Uhr).
    /// </summary>
    private static readonly TimeSpan OfficialLineupProtection = TimeSpan.FromHours(4);

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var requests = 0;

        async Task PauseBeforeRequestAsync()
        {
            if (requests++ > 0)
            {
                await Task.Delay(RequestPause, ct);
            }
        }

        await playerFirstNameService.FillMissingAsync(ct);

        var batch = await startingChanceService.StartBatchAsync(DateTimeOffset.UtcNow, ct);
        var ownPlayerIds = batch.OwnersByPlayer.Keys.ToList();
        var competitionIds = await dbContext.Players
            .Where(p => ownPlayerIds.Contains(p.Id))
            .Select(p => p.CompetitionId)
            .Distinct()
            .ToListAsync(ct);

        IReadOnlyList<LigaInsiderInjury> injuries = [];
        if (competitionIds.Count > 0)
        {
            await PauseBeforeRequestAsync();
            injuries = await startingChanceService.LoadInjuriesAsync(ct);
        }

        var summary = batch.Summary;
        var officialTeams = await startingChanceService.TeamsWithOfficialLineupSinceAsync(
            batch.ScrapedAt - OfficialLineupProtection, ct);
        foreach (var competitionId in competitionIds)
        {
            var teams = await LoadTeamsAsync(competitionId.ToString(), ct);
            var playersByTeam = (await startingChanceService.CountingPlayers(competitionId, batch.ScrapedAt).ToListAsync(ct))
                .GroupBy(p => p.TeamId)
                .ToDictionary(group => group.Key, group => group.ToList());

            foreach (var (teamId, teamName) in teams)
            {
                if (!LigaInsiderTeamMap.TryGetTeamPage(teamName, out var teamPage))
                {
                    logger.LogWarning("LigaInsider: kein Mapping für Team {TeamName} ({TeamId}) hinterlegt - übersprungen.", teamName, teamId);
                    summary.SkippedTeams++;
                    continue;
                }

                if (!playersByTeam.TryGetValue(teamId, out var teamPlayers))
                {
                    logger.LogInformation("LigaInsider: keine Kickbase-Spieler zu {TeamName} ({TeamId}) gespeichert - übersprungen.", teamName, teamId);
                    summary.SkippedTeams++;
                    continue;
                }

                if (officialTeams.Contains(teamId))
                {
                    logger.LogInformation("LigaInsider: für {TeamName} gilt noch die offizielle Aufstellung - übersprungen.", teamName);
                    summary.SkippedTeams++;
                    continue;
                }

                await PauseBeforeRequestAsync();
                await startingChanceService.ScrapeTeamAsync(
                    batch, teamName, teamPage, teamPlayers, injuries, StartingChanceOrigin.PredictedLineup, ct);
            }
        }

        await startingChanceService.SaveAndNotifyAsync(batch, ct);

        var retentionLimit = batch.ScrapedAt - Retention;
        var deleted = await dbContext.LineupPredictions.Where(l => l.ScrapedAt < retentionLimit).ExecuteDeleteAsync(ct);

        logger.LogInformation(
            "LigaInsider-Scrape fertig: {TeamCount} Vereine ausgewertet, {SkippedCount} übersprungen, {PredictionCount} Prognosen "
            + "({Certain} sicher, {Expected} erwartet, {Uncertain} unsicher, {Unlikely} unwahrscheinlich, {RuledOut} fallen aus), "
            + "{InjuryCount} Einträge auf der Seite der Verletzten, {UnmatchedCount} LigaInsider-Spieler ohne Kickbase-Treffer, "
            + "{AmbiguousCount} Spieler wegen mehrdeutiger Namen ausgelassen, "
            + "{DowngradeCount} Meldungen zu eigenen Spielern, {SellAlertCount} neue Verkaufs-Alarme, {DeletedCount} alte Prognosen gelöscht.",
            summary.Teams, summary.SkippedTeams, summary.Predictions,
            summary.ByChance[StartingChance.Certain], summary.ByChance[StartingChance.Expected], summary.ByChance[StartingChance.Uncertain],
            summary.ByChance[StartingChance.Unlikely], summary.ByChance[StartingChance.RuledOut],
            injuries.Count, summary.Unmatched, summary.Ambiguous, batch.Notifications.Count, batch.NewSellAlerts.Count, deleted);
    }

    /// <summary>
    /// Vereine der Competition aus Kickbases Liga-Tabelle (ein Aufruf je Competition, wie bisher).
    /// Scheitert er, die zuletzt gespeicherten Vereine (TransferMarketScanJob schreibt sie).
    /// </summary>
    private async Task<IReadOnlyList<(string Id, string Name)>> LoadTeamsAsync(string competitionId, CancellationToken ct)
    {
        try
        {
            var table = await kickbaseApiClient.GetCompetitionTableAsync(competitionId, ct);
            return table.Select(team => (team.Id, team.Name)).ToList();
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "LigaInsider: Liga-Tabelle für Competition {CompetitionId} konnte nicht geladen werden - nehme die gespeicherten Vereine.", competitionId);
            var stored = await dbContext.Teams.AsNoTracking()
                .Where(team => team.CompetitionId == competitionId)
                .Select(team => new { team.Id, team.Name })
                .ToListAsync(ct);
            return stored.Select(team => (team.Id, team.Name)).ToList();
        }
    }
}
