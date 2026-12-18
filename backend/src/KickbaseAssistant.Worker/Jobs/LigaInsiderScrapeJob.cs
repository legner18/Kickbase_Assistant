using KickbaseAssistant.Domain.Notifications;
using System.Text;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Startelf-Wahrscheinlichkeit und Aufstellungs-Wächter (Phase 4). Je Lauf einmal LigaInsiders Seite
/// der Verletzten und Gesperrten, danach nacheinander (1 s Pause) die voraussichtliche Aufstellung
/// jedes Vereins aus der Liga-Tabelle der Competitions mit eigenen Kaderspielern. Für jeden
/// Kickbase-Spieler dieser Vereine (in den letzten 10 Tagen gesehen) entsteht eine LineupPrediction
/// mit Stufe und altem Status (StartingChanceCalculator), alle mit demselben ScrapedAt. So haben
/// Kader, Markt und Aufstellung Daten für alle Spieler, nicht nur für eigene.
///
/// Push (Aufstellungs-Wächter) und Verkaufs-Alarm (SellAlertSignal.LineupDowngrade, gleiche
/// Entprellung wie im SellAlertJob) gibt es nur für Spieler im Kader eines App-Benutzers: beide,
/// wenn der vorige Status "Startelf" war und der neue es nicht mehr ist; nur den Push, wenn ein
/// Spieler neu ausfällt (z. B. von "angeschlagen" zu "verletzt"). Bank zu Startelf löst nichts
/// aus - auch nicht beim ersten Lauf nach der Umstellung, bei dem viele fälschlich als Bank
/// gespeicherte Stammspieler zu Startelf werden.
///
/// Liefert eine Vereinsseite nichts Brauchbares (Fehler, unbekannter Aufbau, keine 11 Positionen),
/// wird für den Verein nichts geschrieben: lieber die vorige Prognose als sichere Starter als Bank.
/// Fehlt die Seite der Verletzten, geht es ohne sie weiter. Prognosen älter als 30 Tage werden am
/// Ende gelöscht.
/// </summary>
[DisallowConcurrentExecution]
public class LigaInsiderScrapeJob(
    KickbaseApiClient kickbaseApiClient,
    LigaInsiderClient ligaInsiderClient,
    AlertPushService alertPushService,
    AppDbContext dbContext,
    ILogger<LigaInsiderScrapeJob> logger) : IJob
{
    private const string Source = "LigaInsider";

    /// <summary>Pause zwischen zwei Seitenabrufen bei LigaInsider.</summary>
    private static readonly TimeSpan RequestPause = TimeSpan.FromSeconds(1);

    /// <summary>Wer so lange nicht mehr von Kickbase kam, gehört vermutlich nicht mehr zum Verein.</summary>
    private static readonly TimeSpan PlayerSeenWithin = TimeSpan.FromDays(10);

    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var requests = 0;

        async Task PauseBeforeRequestAsync()
        {
            if (requests++ > 0)
            {
                await Task.Delay(RequestPause, ct);
            }
        }

        var ownersByPlayer = await dbContext.SquadOwnersByPlayerAsync(ct);
        var ownPlayerIds = ownersByPlayer.Keys.ToList();
        var previousStatuses = await LoadLatestStatusesAsync(ownPlayerIds, ct);
        var competitionIds = await dbContext.Players
            .Where(p => ownPlayerIds.Contains(p.Id))
            .Select(p => p.CompetitionId)
            .Distinct()
            .ToListAsync(ct);

        IReadOnlyList<LigaInsiderInjury> injuries = [];
        if (competitionIds.Count > 0)
        {
            await PauseBeforeRequestAsync();
            try
            {
                injuries = await ligaInsiderClient.GetInjuriesAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "LigaInsider: Seite der Verletzten und Gesperrten konnte nicht geladen werden - weiter ohne sie.");
            }
        }

        var summary = new RunSummary();
        var downgrades = new List<(Player Player, string Label)>();
        var newSellAlerts = new List<(string UserId, Player Player, string Reason)>();
        var seenSince = now - PlayerSeenWithin;

        foreach (var competitionId in competitionIds)
        {
            var teams = await LoadTeamsAsync(competitionId.ToString(), ct);
            var playersByTeam = (await dbContext.Players.AsNoTracking()
                    .Where(p => p.CompetitionId == competitionId && p.LastSeenAt >= seenSince)
                    .ToListAsync(ct))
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

                await PauseBeforeRequestAsync();
                LigaInsiderLineup lineup;
                try
                {
                    lineup = await ligaInsiderClient.GetPredictedLineupAsync(teamPage.Slug, teamPage.Id, ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(ex, "LigaInsider: Scrape für {TeamName} fehlgeschlagen.", teamName);
                    summary.SkippedTeams++;
                    continue;
                }

                if (!lineup.IsComplete)
                {
                    // Grund steht schon im Log (LigaInsiderClient).
                    summary.SkippedTeams++;
                    continue;
                }

                summary.Teams++;
                var teamInjuries = injuries.Where(injury => LigaInsiderTeamMap.IsSameTeam(teamPage.Slug, injury.TeamSlug)).ToList();
                var named = teamPlayers.Select(p => new NamedPlayer(p.Id, p.Name)).ToList();
                var inLineup = LineupPlayerMatcher.Assign(named, lineup.Candidates, c => c.Name, c => c.Slug);
                var onInjuryList = LineupPlayerMatcher.Assign(named, teamInjuries, i => i.PlayerName, i => i.PlayerSlug);
                LogMatchProblems(teamName, inLineup, onInjuryList, summary);

                foreach (var player in teamPlayers)
                {
                    var spot = inLineup.ByPlayerId.TryGetValue(player.Id, out var candidate)
                        ? new PredictedLineupSpot(candidate.IndexInSlot, candidate.CandidatesInSlot, candidate.IconLabel)
                        : (PredictedLineupSpot?)null;
                    if (spot is null
                        && (inLineup.AmbiguousPlayerIds.Contains(player.Id) || onInjuryList.AmbiguousPlayerIds.Contains(player.Id)))
                    {
                        // Mehrdeutiger Name (steht im Log): ohne Treffer wäre es "vermutlich Bank", obwohl
                        // der Spieler vielleicht aufgestellt ist. Die vorige Prognose bleibt stehen.
                        summary.Ambiguous++;
                        continue;
                    }

                    var assessment = StartingChanceCalculator.Assess(
                        spot, onInjuryList.ByPlayerId.TryGetValue(player.Id, out var injury) ? injury.Reason : null);

                    dbContext.LineupPredictions.Add(new LineupPrediction
                    {
                        PlayerId = player.Id,
                        MatchdayNumber = 0, // nicht getrackt, ScrapedAt ist die verlässliche Reihenfolge
                        Status = assessment.Status,
                        StartProbability = assessment.Chance,
                        Source = Source,
                        ScrapedAt = now,
                    });
                    summary.Count(assessment.Chance);

                    if (!ownersByPlayer.TryGetValue(player.Id, out var owners))
                    {
                        continue;
                    }

                    // TryGetValue statt GetValueOrDefault: der Standardwert von LineupStatus ist Starting.
                    LineupStatus? previous = previousStatuses.TryGetValue(player.Id, out var status) ? status : null;
                    if (!StartingChanceCalculator.ShouldNotify(previous, assessment.Status))
                    {
                        continue;
                    }

                    var label = assessment.Reason ?? StartingChanceCalculator.Label(assessment.Chance);
                    downgrades.Add((player, label));
                    if (!StartingChanceCalculator.IsDowngrade(previous, assessment.Status))
                    {
                        // Neu ausgefallen, aber vorher schon nicht in der Startelf: nur Push, kein Verkaufs-Alarm.
                        continue;
                    }

                    var reason = $"Laut LigaInsider nicht mehr in der Startelf ({label})";
                    foreach (var userId in owners)
                    {
                        if (await SellAlertHelper.TryCreateAsync(dbContext, userId, player.Id, SellAlertSignal.LineupDowngrade, reason, ct))
                        {
                            newSellAlerts.Add((userId, player, reason));
                        }
                    }
                }
            }
        }

        await dbContext.SaveChangesAsync(ct);

        if (downgrades.Count > 0)
        {
            foreach (var userId in ownersByPlayer.Values.SelectMany(ids => ids).Distinct())
            {
                var userChanges = downgrades.Where(change => ownersByPlayer[change.Player.Id].Contains(userId)).ToList();
                if (userChanges.Count > 0)
                {
                    await PushChangesAsync(userId, userChanges, ct);
                }
            }
        }

        if (newSellAlerts.Count > 0)
        {
            foreach (var userAlerts in newSellAlerts.GroupBy(alert => alert.UserId))
            {
                await PushSellAlertsAsync(userAlerts.Key, userAlerts.Select(alert => (alert.Player, alert.Reason)).ToList(), ct);
            }
        }

        var retentionLimit = now - Retention;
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
            injuries.Count, summary.Unmatched, summary.Ambiguous, downgrades.Count, newSellAlerts.Count, deleted);
    }

    /// <summary>Neuester gespeicherter Status je Spieler (nur die eigenen, für den Vergleich).</summary>
    private async Task<Dictionary<string, LineupStatus>> LoadLatestStatusesAsync(IReadOnlyCollection<string> playerIds, CancellationToken ct) =>
        await dbContext.LineupPredictions
            .Where(l => playerIds.Contains(l.PlayerId))
            .GroupBy(l => l.PlayerId)
            .Select(predictions => new
            {
                PlayerId = predictions.Key,
                predictions.OrderByDescending(l => l.ScrapedAt).First().Status,
            })
            .ToDictionaryAsync(latest => latest.PlayerId, latest => latest.Status, ct);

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

    private void LogMatchProblems(
        string teamName,
        PlayerAssignment<LigaInsiderLineupCandidate> inLineup,
        PlayerAssignment<LigaInsiderInjury> onInjuryList,
        RunSummary summary)
    {
        foreach (var conflict in inLineup.Conflicts.Concat(onInjuryList.Conflicts))
        {
            logger.LogWarning("LigaInsider ({TeamName}): {Conflict}", teamName, conflict);
        }

        var unmatched = inLineup.Unmatched.Select(c => c.Name).Concat(onInjuryList.Unmatched.Select(i => i.PlayerName)).ToList();
        if (unmatched.Count > 0)
        {
            logger.LogInformation(
                "LigaInsider ({TeamName}): kein Kickbase-Spieler gefunden zu {Names}.", teamName, string.Join(", ", unmatched));
            summary.Unmatched += unmatched.Count;
        }
    }

    private async Task PushSellAlertsAsync(string userId, List<(Player Player, string Reason)> alerts, CancellationToken ct)
    {
        var body = new StringBuilder();
        foreach (var (player, reason) in alerts)
        {
            body.AppendLine($"{player.Name}: {reason}");
        }

        await alertPushService.SendAsync(
            userId: userId,
            kind: AlertKind.SellAlert,
            title: "Verkaufs-Alarm 💰",
            message: body.ToString().TrimEnd(),
            tags: "money_with_wings,warning",
            route: "verkaufs-alarm",
            ct: ct);
    }

    private async Task PushChangesAsync(string userId, List<(Player Player, string Label)> changedPlayers, CancellationToken ct)
    {
        var body = new StringBuilder();
        foreach (var (player, label) in changedPlayers)
        {
            body.AppendLine($"{player.Name}: {label}");
        }

        await alertPushService.SendAsync(
            userId: userId,
            kind: AlertKind.Lineup,
            title: "Aufstellungs-Wächter",
            message: body.ToString().TrimEnd(),
            tags: "warning,soccer",
            route: "aufstellung",
            ct: ct);
    }

    private sealed class RunSummary
    {
        public int Teams { get; set; }
        public int SkippedTeams { get; set; }
        public int Predictions { get; private set; }
        public int Unmatched { get; set; }
        public int Ambiguous { get; set; }
        public Dictionary<StartingChance, int> ByChance { get; } = Enum.GetValues<StartingChance>().ToDictionary(chance => chance, _ => 0);

        public void Count(StartingChance chance)
        {
            Predictions++;
            ByChance[chance]++;
        }
    }
}
