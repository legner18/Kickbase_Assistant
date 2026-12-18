using System.Text;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>Woher eine Einstufung kommt: bestimmt die Quelle in der Datenbank und die Texte der Meldungen.</summary>
public enum StartingChanceOrigin
{
    /// <summary>Voraussichtliche Aufstellung der Vereinsseite (regulärer Scrape um 9, 13 und 18 Uhr).</summary>
    PredictedLineup,

    /// <summary>Vereinsseite neu gelesen, weil LigaInsider die offizielle Aufstellung gemeldet hat.</summary>
    AfterOfficialLineup,

    /// <summary>Offizielle Startelf aus dem Titel der LigaInsider-News.</summary>
    OfficialStartingEleven,
}

/// <summary>
/// Ein Lauf des Aufstellungs-Wächters: Prognosen (alle mit <see cref="ScrapedAt"/>), Meldungen und neue
/// Verkaufs-Alarme, bis <see cref="StartingChanceService.SaveAndNotifyAsync"/> sie speichert und verschickt.
/// </summary>
public sealed class StartingChanceBatch(
    DateTimeOffset scrapedAt,
    IReadOnlyDictionary<string, HashSet<string>> ownersByPlayer,
    IReadOnlyDictionary<string, LineupStatus> previousStatuses)
{
    public DateTimeOffset ScrapedAt { get; } = scrapedAt;

    /// <summary>App-Benutzer je Spieler-Id, die ihn in einer aktiven Liga im Kader haben.</summary>
    public IReadOnlyDictionary<string, HashSet<string>> OwnersByPlayer { get; } = ownersByPlayer;

    /// <summary>Status der neuesten Prognose vor diesem Lauf, nur für eigene Spieler (für den Vergleich).</summary>
    public IReadOnlyDictionary<string, LineupStatus> PreviousStatuses { get; } = previousStatuses;

    /// <summary>Zeilen für den Push des Aufstellungs-Wächters.</summary>
    public List<(Player Player, string Line)> Notifications { get; } = [];

    public List<(string UserId, Player Player, string Reason)> NewSellAlerts { get; } = [];

    public StartingChanceSummary Summary { get; } = new();
}

/// <summary>Zahlen eines Laufs für das Log.</summary>
public sealed class StartingChanceSummary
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

/// <summary>
/// Startelf-Wahrscheinlichkeit und Aufstellungs-Wächter (Phase 4), gemeinsam für den
/// LigaInsiderScrapeJob (alle Vereine, dreimal täglich) und den LigaInsiderNewsJob (ein Verein,
/// sobald LigaInsider seine offizielle Aufstellung meldet, siehe OfficialLineupService).
///
/// Für jeden übergebenen Kickbase-Spieler eines Vereins entsteht eine LineupPrediction mit Stufe und
/// altem Status (StartingChanceCalculator), alle mit dem ScrapedAt des Laufs. So haben Kader, Markt und
/// Aufstellung Daten für alle Spieler, nicht nur für eigene.
///
/// Push (Aufstellungs-Wächter) und Verkaufs-Alarm (SellAlertSignal.LineupDowngrade, gleiche
/// Entprellung wie im SellAlertJob) gibt es nur für Spieler im Kader eines App-Benutzers: beide, wenn
/// der vorige Status "Startelf" war und der neue es nicht mehr ist; nur den Push, wenn ein Spieler neu
/// ausfällt (z. B. von "angeschlagen" zu "verletzt"). Bank zu Startelf löst nichts aus - auch nicht
/// beim ersten Lauf nach der Umstellung, bei dem viele fälschlich als Bank gespeicherte Stammspieler
/// zu Startelf werden.
///
/// Liefert eine Vereinsseite nichts Brauchbares (Fehler, unbekannter Aufbau, keine 11 Positionen),
/// wird für den Verein nichts geschrieben: lieber die vorige Prognose als sichere Starter als Bank.
/// </summary>
public class StartingChanceService(
    LigaInsiderClient ligaInsiderClient,
    AlertPushService alertPushService,
    AppDbContext dbContext,
    ILogger<StartingChanceService> logger)
{
    private const string PredictedSource = "LigaInsider";
    private const string StartingElevenSource = "LigaInsider (Startelf)";
    private const string AfterOfficialLineupSource = "LigaInsider (nach Aufstellung)";

    /// <summary>Wer so lange nicht mehr von Kickbase kam, gehört vermutlich nicht mehr zum Verein.</summary>
    public static readonly TimeSpan PlayerSeenWithin = TimeSpan.FromDays(10);

    /// <summary>
    /// Kickbase-Vereine, für die seit <paramref name="since"/> eine offizielle Aufstellung übernommen
    /// wurde. Der reguläre Scrape lässt sie aus, damit die Vorschau der Vereinsseite die offizielle
    /// Startelf nicht wieder überschreibt (und keine falschen Meldungen auslöst).
    /// </summary>
    public async Task<HashSet<string>> TeamsWithOfficialLineupSinceAsync(DateTimeOffset since, CancellationToken ct)
    {
        var teamIds = await dbContext.LineupPredictions
            .Where(l => l.ScrapedAt >= since && (l.Source == StartingElevenSource || l.Source == AfterOfficialLineupSource))
            .Join(dbContext.Players, l => l.PlayerId, p => p.Id, (l, p) => p.TeamId)
            .Distinct()
            .ToListAsync(ct);
        return [.. teamIds];
    }

    /// <summary>Beginnt einen Lauf: lädt, wem welcher Spieler gehört, und deren bisherigen Status.</summary>
    public async Task<StartingChanceBatch> StartBatchAsync(DateTimeOffset scrapedAt, CancellationToken ct)
    {
        var ownersByPlayer = await dbContext.SquadOwnersByPlayerAsync(ct);
        var previousStatuses = await LoadLatestStatusesAsync(ownersByPlayer.Keys.ToList(), ct);
        return new StartingChanceBatch(scrapedAt, ownersByPlayer, previousStatuses);
    }

    /// <summary>Kickbase-Spieler einer Competition, die für ihren Verein zählen (in den letzten 10 Tagen gesehen).</summary>
    public IQueryable<Player> CountingPlayers(int competitionId, DateTimeOffset now)
    {
        var seenSince = now - PlayerSeenWithin;
        return dbContext.Players.AsNoTracking()
            .Where(p => p.CompetitionId == competitionId && p.LastSeenAt >= seenSince);
    }

    /// <summary>Neuester gespeicherter Status je Spieler.</summary>
    public async Task<Dictionary<string, LineupStatus>> LoadLatestStatusesAsync(IReadOnlyCollection<string> playerIds, CancellationToken ct) =>
        await dbContext.LineupPredictions
            .Where(l => playerIds.Contains(l.PlayerId))
            .GroupBy(l => l.PlayerId)
            .Select(predictions => new
            {
                PlayerId = predictions.Key,
                predictions.OrderByDescending(l => l.ScrapedAt).First().Status,
            })
            .ToDictionaryAsync(latest => latest.PlayerId, latest => latest.Status, ct);

    /// <summary>LigaInsiders Seite der Verletzten und Gesperrten (ein Abruf); fehlt sie, geht es ohne sie weiter.</summary>
    public async Task<IReadOnlyList<LigaInsiderInjury>> LoadInjuriesAsync(CancellationToken ct)
    {
        try
        {
            return await ligaInsiderClient.GetInjuriesAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "LigaInsider: Seite der Verletzten und Gesperrten konnte nicht geladen werden - weiter ohne sie.");
            return [];
        }
    }

    /// <summary>
    /// Liest die Vereinsseite (ein Abruf) und stuft jeden übergebenen Spieler des Vereins ein. False,
    /// wenn die Seite nichts Brauchbares liefert - dann wird nichts geschrieben, der Grund steht im Log.
    /// </summary>
    public async Task<bool> ScrapeTeamAsync(
        StartingChanceBatch batch,
        string teamName,
        (string Slug, string Id) teamPage,
        IReadOnlyList<Player> teamPlayers,
        IReadOnlyList<LigaInsiderInjury> injuries,
        StartingChanceOrigin origin,
        CancellationToken ct)
    {
        var summary = batch.Summary;
        LigaInsiderLineup lineup;
        try
        {
            lineup = await ligaInsiderClient.GetPredictedLineupAsync(teamPage.Slug, teamPage.Id, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "LigaInsider: Scrape für {TeamName} fehlgeschlagen.", teamName);
            summary.SkippedTeams++;
            return false;
        }

        if (!lineup.IsComplete)
        {
            // Grund steht schon im Log (LigaInsiderClient).
            summary.SkippedTeams++;
            return false;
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
            AddPrediction(
                batch, player, assessment, origin == StartingChanceOrigin.AfterOfficialLineup ? AfterOfficialLineupSource : PredictedSource);
            await CheckAlertsAsync(batch, player, assessment, origin, ct);
        }

        return true;
    }

    /// <summary>
    /// Übernimmt die offizielle Startelf (Stufen aus <see cref="StartingElevenAssessor"/>) für alle
    /// übergebenen Spieler des Vereins - ohne Abruf bei LigaInsider.
    /// </summary>
    public async Task ApplyStartingElevenAsync(
        StartingChanceBatch batch,
        IReadOnlyList<Player> teamPlayers,
        IReadOnlyDictionary<string, StartingChanceAssessment> assessments,
        CancellationToken ct)
    {
        batch.Summary.Teams++;
        foreach (var player in teamPlayers)
        {
            if (assessments.TryGetValue(player.Id, out var assessment))
            {
                AddPrediction(batch, player, assessment, StartingElevenSource);
                await CheckAlertsAsync(batch, player, assessment, StartingChanceOrigin.OfficialStartingEleven, ct);
            }
        }
    }

    /// <summary>Speichert Prognosen und Verkaufs-Alarme des Laufs und verschickt danach die Pushes je Benutzer.</summary>
    public async Task SaveAndNotifyAsync(StartingChanceBatch batch, CancellationToken ct)
    {
        await dbContext.SaveChangesAsync(ct);

        if (batch.Notifications.Count > 0)
        {
            foreach (var userId in batch.OwnersByPlayer.Values.SelectMany(ids => ids).Distinct())
            {
                var lines = batch.Notifications
                    .Where(change => batch.OwnersByPlayer[change.Player.Id].Contains(userId))
                    .Select(change => change.Line)
                    .ToList();
                if (lines.Count > 0)
                {
                    await PushChangesAsync(userId, lines, ct);
                }
            }
        }

        foreach (var userAlerts in batch.NewSellAlerts.GroupBy(alert => alert.UserId))
        {
            await PushSellAlertsAsync(userAlerts.Key, userAlerts.Select(alert => (alert.Player, alert.Reason)).ToList(), ct);
        }
    }

    private void AddPrediction(StartingChanceBatch batch, Player player, StartingChanceAssessment assessment, string source)
    {
        dbContext.LineupPredictions.Add(new LineupPrediction
        {
            PlayerId = player.Id,
            MatchdayNumber = 0, // nicht getrackt, ScrapedAt ist die verlässliche Reihenfolge
            Status = assessment.Status,
            StartProbability = assessment.Chance,
            Source = source,
            ScrapedAt = batch.ScrapedAt,
        });
        batch.Summary.Count(assessment.Chance);
    }

    /// <summary>Meldung und Verkaufs-Alarm für eigene Spieler, siehe Klassenbeschreibung.</summary>
    private async Task CheckAlertsAsync(
        StartingChanceBatch batch, Player player, StartingChanceAssessment assessment, StartingChanceOrigin origin, CancellationToken ct)
    {
        if (!batch.OwnersByPlayer.TryGetValue(player.Id, out var owners))
        {
            return;
        }

        // TryGetValue statt GetValueOrDefault: der Standardwert von LineupStatus ist Starting.
        LineupStatus? previous = batch.PreviousStatuses.TryGetValue(player.Id, out var status) ? status : null;
        if (!StartingChanceCalculator.ShouldNotify(previous, assessment.Status))
        {
            return;
        }

        var label = assessment.Reason ?? StartingChanceCalculator.Label(assessment.Chance);
        batch.Notifications.Add((player, PushLine(origin, player, label)));
        if (!StartingChanceCalculator.IsDowngrade(previous, assessment.Status))
        {
            // Neu ausgefallen, aber vorher schon nicht in der Startelf: nur Push, kein Verkaufs-Alarm.
            return;
        }

        var reason = SellAlertReason(origin, label);
        foreach (var userId in owners)
        {
            if (await SellAlertHelper.TryCreateAsync(dbContext, userId, player.Id, SellAlertSignal.LineupDowngrade, reason, ct))
            {
                batch.NewSellAlerts.Add((userId, player, reason));
            }
        }
    }

    private static string PushLine(StartingChanceOrigin origin, Player player, string label) => origin switch
    {
        StartingChanceOrigin.OfficialStartingEleven => $"Offizielle Startelf: {player.Name} steht nicht drin",
        StartingChanceOrigin.AfterOfficialLineup => $"Offizielle Aufstellung: {player.Name} – {label}",
        _ => $"{player.Name}: {label}",
    };

    private static string SellAlertReason(StartingChanceOrigin origin, string label) => origin switch
    {
        StartingChanceOrigin.OfficialStartingEleven => "Nicht in der offiziellen Startelf",
        StartingChanceOrigin.AfterOfficialLineup => $"Laut LigaInsider nach der offiziellen Aufstellung nicht in der Startelf ({label})",
        _ => $"Laut LigaInsider nicht mehr in der Startelf ({label})",
    };

    private void LogMatchProblems(
        string teamName,
        PlayerAssignment<LigaInsiderLineupCandidate> inLineup,
        PlayerAssignment<LigaInsiderInjury> onInjuryList,
        StartingChanceSummary summary)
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

    private async Task PushChangesAsync(string userId, List<string> lines, CancellationToken ct)
    {
        await alertPushService.SendAsync(
            userId: userId,
            kind: AlertKind.Lineup,
            title: "Aufstellungs-Wächter",
            message: string.Join('\n', lines),
            tags: "warning,soccer",
            route: "aufstellung",
            ct: ct);
    }
}
