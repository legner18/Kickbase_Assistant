using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.LigaInsider;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Offizielle Startelf aus den LigaInsider-News (LigaInsiderNewsJob, für neue Vereins-News).
/// Meldet LigaInsider die Aufstellung eines Vereins - etwa eine Stunde vor dem Anpfiff -, werden die
/// Prognosen seiner Spieler sofort aktualisiert und eigene Spieler, die nicht drinstehen, gemeldet,
/// statt erst beim nächsten regulären Scrape (9, 13, 18 Uhr).
///
/// Steht die Startelf vollständig im Titel (genau elf Namen, jeder eindeutig einem Kickbase-Spieler des
/// Vereins zugeordnet), kostet das keinen weiteren Abruf: drin = sicher, nicht drin = unwahrscheinlich
/// bzw. weiter "fällt aus" (StartingElevenAssessor). Sonst wird nur die Vereinsseite neu gelesen, mit
/// genau der Logik des regulären Scrapes - ein Abruf je Verein, die Seite der Verletzten höchstens
/// einmal je Lauf, 1 s Pause vor jedem Abruf.
///
/// Nur, wenn der Verein laut Spielplan (LiveMatches) gerade ein Ligaspiel hat - Anpfiff höchstens
/// 3 Stunden voraus oder 2 Stunden zurück. So verdrängt weder die Aufstellung eines Pokal- oder
/// Europapokalspiels noch eine alte News nach einem Ausfall des Workers die Prognose fürs nächste
/// Ligaspiel.
/// </summary>
public class OfficialLineupService(
    StartingChanceService startingChanceService,
    AppDbContext dbContext,
    ILogger<OfficialLineupService> logger)
{
    /// <summary>Pause vor jedem weiteren Abruf bei LigaInsider (die News-Übersicht kam gerade erst).</summary>
    private static readonly TimeSpan RequestPause = TimeSpan.FromSeconds(1);

    /// <summary>So lange vor dem Anpfiff zählt eine Aufstellung (LigaInsider meldet sie etwa eine Stunde vorher).</summary>
    private static readonly TimeSpan KickoffAhead = TimeSpan.FromHours(3);

    /// <summary>So lange nach dem Anpfiff zählt sie noch (das Spiel läuft, die News kam spät).</summary>
    private static readonly TimeSpan KickoffBehind = TimeSpan.FromHours(2);

    public async Task ApplyAsync(IReadOnlyList<LigaInsiderNews> newNews, CancellationToken ct)
    {
        var clubs = FindClubs(newNews);
        if (clubs.Count == 0)
        {
            return;
        }

        var batch = await startingChanceService.StartBatchAsync(DateTimeOffset.UtcNow, ct);
        IReadOnlyList<LigaInsiderInjury>? injuries = null;
        var fromPage = new List<string>();
        var fromTitle = new List<string>();

        foreach (var club in clubs)
        {
            var team = await FindTeamWithMatchAsync(club.KickbaseTeamName, batch.ScrapedAt, ct);
            if (team is null)
            {
                continue;
            }

            var players = await startingChanceService.CountingPlayers(team.Value.CompetitionId, batch.ScrapedAt)
                .Where(p => p.TeamId == team.Value.TeamId)
                .ToListAsync(ct);
            if (players.Count == 0)
            {
                logger.LogInformation(
                    "LigaInsider: offizielle Aufstellung von {TeamName}, aber keine Kickbase-Spieler des Vereins gespeichert - übersprungen.",
                    club.KickbaseTeamName);
                continue;
            }

            if (await TryApplyStartingElevenAsync(batch, club, players, ct))
            {
                fromTitle.Add(club.KickbaseTeamName);
                continue;
            }

            if (injuries is null)
            {
                await Task.Delay(RequestPause, ct);
                injuries = await startingChanceService.LoadInjuriesAsync(ct);
            }

            await Task.Delay(RequestPause, ct);
            if (await startingChanceService.ScrapeTeamAsync(
                    batch, club.KickbaseTeamName, club.TeamPage, players, injuries, StartingChanceOrigin.AfterOfficialLineup, ct))
            {
                fromPage.Add(club.KickbaseTeamName);
            }
        }

        if (fromTitle.Count == 0 && fromPage.Count == 0)
        {
            return;
        }

        await startingChanceService.SaveAndNotifyAsync(batch, ct);
        logger.LogInformation(
            "Offizielle Aufstellung übernommen: Startelf aus dem Titel für {FromTitle}, Vereinsseite neu gelesen für {FromPage}; "
            + "{PredictionCount} Prognosen, {NotificationCount} Meldungen zu eigenen Spielern, {SellAlertCount} neue Verkaufs-Alarme.",
            fromTitle.Count == 0 ? "-" : string.Join(", ", fromTitle),
            fromPage.Count == 0 ? "-" : string.Join(", ", fromPage),
            batch.Summary.Predictions, batch.Notifications.Count, batch.NewSellAlerts.Count);
    }

    /// <summary>Vereine mit einer neuen Aufstellungs-News; je Verein zählt nur die neueste.</summary>
    private List<LineupNewsClub> FindClubs(IReadOnlyList<LigaInsiderNews> newNews)
    {
        var clubs = new List<LineupNewsClub>();
        foreach (var news in newNews.Where(LigaInsiderLineupNews.IsLineupNews).OrderByDescending(news => news.Id))
        {
            if (!LigaInsiderLineupNews.TryGetClub(news, out var kickbaseTeamName, out var teamPage))
            {
                logger.LogInformation(
                    "LigaInsider: Aufstellung in den News, aber kein hinterlegter Verein in der Adresse - übersprungen: {Title} ({Url})",
                    news.Title, news.Url);
                continue;
            }

            if (clubs.All(club => club.TeamPage.Slug != teamPage.Slug))
            {
                clubs.Add(new LineupNewsClub(news, kickbaseTeamName, teamPage));
            }
        }

        return clubs;
    }

    /// <summary>
    /// Kickbase-Verein zum Kurznamen ("Köln"), wenn er laut Spielplan gerade ein Spiel hat. Die Vereine
    /// schreibt der Transfermarkt-Scan (Teams); fehlen sie, helfen die Spieler mit diesem Vereinsnamen.
    /// </summary>
    private async Task<(string TeamId, int CompetitionId)?> FindTeamWithMatchAsync(
        string kickbaseTeamName, DateTimeOffset now, CancellationToken ct)
    {
        var candidates = (await dbContext.Teams.AsNoTracking()
                .Where(team => team.Name == kickbaseTeamName)
                .Select(team => new { team.Id, team.CompetitionId })
                .ToListAsync(ct))
            .Select(team => (TeamId: team.Id, CompetitionId: team.CompetitionId))
            .ToList();
        if (candidates.Count == 0)
        {
            candidates = (await dbContext.Players.AsNoTracking()
                    .Where(player => player.TeamName == kickbaseTeamName)
                    .Select(player => new { player.TeamId, player.CompetitionId })
                    .Distinct()
                    .ToListAsync(ct))
                .Select(player => (player.TeamId, CompetitionId: player.CompetitionId.ToString()))
                .ToList();
        }

        if (candidates.Count == 0)
        {
            logger.LogInformation(
                "LigaInsider: offizielle Aufstellung von {TeamName}, aber kein solcher Kickbase-Verein gespeichert - übersprungen.",
                kickbaseTeamName);
            return null;
        }

        var earliest = now - KickoffBehind;
        var latest = now + KickoffAhead;
        foreach (var (teamId, competitionId) in candidates)
        {
            var hasMatch = await dbContext.LiveMatches.AnyAsync(
                match => match.CompetitionId == competitionId
                    && (match.HomeTeamId == teamId || match.AwayTeamId == teamId)
                    && match.KickoffAt >= earliest
                    && match.KickoffAt <= latest,
                ct);
            if (hasMatch && int.TryParse(competitionId, out var competition))
            {
                return (teamId, competition);
            }
        }

        logger.LogInformation(
            "LigaInsider: offizielle Aufstellung von {TeamName}, aber laut Spielplan kein Ligaspiel um diese Zeit "
            + "(Pokal, Europapokal oder alte News) - übersprungen.",
            kickbaseTeamName);
        return null;
    }

    /// <summary>Übernimmt die Startelf aus dem Titel; false, wenn sie fehlt oder nicht eindeutig zuzuordnen ist.</summary>
    private async Task<bool> TryApplyStartingElevenAsync(
        StartingChanceBatch batch, LineupNewsClub club, IReadOnlyList<Player> players, CancellationToken ct)
    {
        var names = LigaInsiderLineupNews.ParseStartingEleven(club.News.Title);
        if (names is null)
        {
            logger.LogInformation(
                "LigaInsider: offizielle Aufstellung von {TeamName} ohne vollständige Startelf im Titel (\"{Title}\") - lese die Vereinsseite neu.",
                club.KickbaseTeamName, club.News.Title);
            return false;
        }

        var latestStatuses = await startingChanceService.LoadLatestStatusesAsync(players.Select(player => player.Id).ToList(), ct);
        var result = StartingElevenAssessor.Assess(
            players.Select(player => new NamedPlayer(player.Id, player.Name, player.FirstName)).ToList(), names, latestStatuses);
        if (result.Assessments is null)
        {
            foreach (var conflict in result.Conflicts)
            {
                logger.LogWarning("LigaInsider ({TeamName}): {Conflict}", club.KickbaseTeamName, conflict);
            }

            logger.LogInformation(
                "LigaInsider: Startelf von {TeamName} nicht eindeutig zuzuordnen (ohne Kickbase-Spieler: {Names}) - lese die Vereinsseite neu.",
                club.KickbaseTeamName, result.Unmatched.Count == 0 ? "-" : string.Join(", ", result.Unmatched));
            return false;
        }

        await startingChanceService.ApplyStartingElevenAsync(batch, players, result.Assessments, ct);
        return true;
    }

    private sealed record LineupNewsClub(LigaInsiderNews News, string KickbaseTeamName, (string Slug, string Id) TeamPage);
}
