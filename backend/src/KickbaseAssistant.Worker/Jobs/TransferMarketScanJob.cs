using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Phase 7 (Transfermarkt-Scanner): scores every player currently listed on each active league's
/// transfer market from three equally-weighted 0-100 signals - exactly the three from the plan:
///
/// - Momentum: % market-value change over the last 14 calendar days of the 92-day history
///   (MarketValueChangeCalculator), linearly mapped so +-10% hits the 0/100 ends (50 = flat).
/// - Lineup: latest LigaInsider-derived LineupPrediction, by start probability (Certain=100,
///   Expected=80, Uncertain=50, Unlikely=20, RuledOut=0; older rows by status). LigaInsiderScrapeJob
///   writes predictions for every player of every team in the competition (see its notes).
/// - Fixtures: average league placement of the player's next up-to-3 opponents (placement 1 =
///   toughest, 18 = easiest) in matches that haven't kicked off yet, normalized to 0-100 via
///   FixtureDifficultyCalculator.ComputeScore - "Restprogramm" from the plan, kept basic (doesn't
///   account for home/away, form, etc.).
///
/// This is a full-refresh snapshot job, not a history log: MarketScanResult rows for a league are
/// cleared and rewritten every run, since "what's on the market right now" is what matters. If the
/// market, table or matchdays can't be loaded, the league keeps the ratings of the previous run.
///
/// The same three signals are also applied to the user's own squad in each league (SquadPlayerScore,
/// same full-refresh semantics) - a "sell recommendation" view rather than a "buy recommendation"
/// one: a LOW score on an owned player means bad momentum/lineup/fixtures, worth reviewing for a
/// sale. Reuses the table/matchday data already fetched for market scoring, no extra Kickbase calls.
///
/// Also owns TeamFixture (Umbauplan "Gegnerstärke"): once per competition per run, the next 5
/// fixtures for every team in that competition (not just teams with known players) are written via
/// FixtureDifficultyCalculator.ComputeUpcomingFixtures, so the player-detail page has data for any
/// player regardless of whether they're currently on a market/squad.
///
/// Die Bewertung eines Spielers steckt im MarketPlayerScorer. Zwischen zwei Scans führt LiveMarketJob
/// die Liste jede Minute nach (MarketScanLiveUpdater) und bewertet neue Angebote mit den hier geladenen
/// Tabellen- und Spielplandaten (MarketScanState) - läuft gerade der Scan, wartet er kurz darauf.
/// </summary>
[JobInfo("Transfermarkt-Scan", "Bewertet alle Spieler auf dem Transfermarkt und im eigenen Kader.", MissedRun = MissedRun.SameDay)]
public class TransferMarketScanJob(
    KickbaseApiClient kickbaseApiClient,
    MarketPlayerScorer scorer,
    MarketScanState scanState,
    AppDbContext dbContext,
    ILogger<TransferMarketScanJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        await scanState.WriteLock.WaitAsync(ct);
        try
        {
            await ScanAsync(ct);
        }
        finally
        {
            scanState.WriteLock.Release();
        }
    }

    internal async Task ScanAsync(CancellationToken ct)
    {
        // Markt je Liga über ein Mitglied laden; Kader-Bewertungen für jeden App-Benutzer der Liga.
        var members = await dbContext.SyncMembersAsync(ct);
        var appUsersByLeague = members.GroupBy(m => m.League.Id).ToDictionary(g => g.Key, g => g.Select(m => m.UserId).ToList());
        var activeLeagues = members.OnePerLeague();

        var placementsByCompetition = new Dictionary<string, Dictionary<string, int>>();
        var teamNamesByCompetition = new Dictionary<string, Dictionary<string, string>>();
        var matchdaysByCompetition = new Dictionary<string, IReadOnlyList<KickbaseMatchdayDto>>();
        var flatMatchesByCompetition = new Dictionary<string, List<FixtureMatch>>();
        var teamFixturesWritten = new HashSet<string>();
        var totalScanned = 0;

        var totalSquadScored = 0;

        foreach (var member in activeLeagues)
        {
            var league = member.League;
            using var account = KickbaseAccountContext.Use(member.UserId);

            IReadOnlyList<KickbaseMarketPlayerDto> marketPlayers;
            try
            {
                marketPlayers = await kickbaseApiClient.GetMarketAsync(league.Id, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Transfermarkt-Scan: Markt für Liga {LeagueName} konnte nicht geladen werden.", league.Name);
                continue;
            }

            Dictionary<string, int> placements;
            Dictionary<string, string> teamNames;
            IReadOnlyList<KickbaseMatchdayDto> matchdays;
            try
            {
                if (!placementsByCompetition.TryGetValue(league.CompetitionId, out placements!)
                    || !teamNamesByCompetition.TryGetValue(league.CompetitionId, out teamNames!))
                {
                    var table = await kickbaseApiClient.GetCompetitionTableAsync(league.CompetitionId, ct);
                    placements = table.ToDictionary(t => t.Id, t => t.CurrentPlacement);
                    teamNames = table.ToDictionary(t => t.Id, t => t.Name);
                    placementsByCompetition[league.CompetitionId] = placements;
                    teamNamesByCompetition[league.CompetitionId] = teamNames;
                    await UpsertTeamsAsync(league.CompetitionId, table, ct);
                }

                if (!matchdaysByCompetition.TryGetValue(league.CompetitionId, out matchdays!))
                {
                    matchdays = await kickbaseApiClient.GetMatchdaysAsync(league.CompetitionId, ct);
                    matchdaysByCompetition[league.CompetitionId] = matchdays;
                    flatMatchesByCompetition[league.CompetitionId] = matchdays
                        .SelectMany(md => md.Matches.Select(m => new FixtureMatch(md.Day, m.KickoffAt, m.HomeTeamId, m.AwayTeamId)))
                        .ToList();
                }

                if (teamFixturesWritten.Add(league.CompetitionId))
                {
                    await WriteTeamFixturesAsync(league.CompetitionId, flatMatchesByCompetition[league.CompetitionId], placements, teamNames, ct);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Transfermarkt-Scan: Tabellen-/Spieltag-Daten für Liga {LeagueName} konnten nicht geladen werden.", league.Name);
                continue;
            }

            var scoringData = new MarketScoringData(
                placements, teamNames, flatMatchesByCompetition[league.CompetitionId], DateTimeOffset.UtcNow);
            scanState.Remember(league.Id, scoringData);

            // Erst jetzt, mit allen neuen Daten in der Hand - sonst stünde die Liga nach einem Fehler oben
            // bis zum nächsten Scan ohne Bewertungen da.
            dbContext.MarketScanResults.RemoveRange(await dbContext.MarketScanResults.Where(r => r.LeagueId == league.Id).ToListAsync(ct));
            dbContext.SquadPlayerScores.RemoveRange(await dbContext.SquadPlayerScores.Where(r => r.LeagueId == league.Id).ToListAsync(ct));

            foreach (var marketPlayer in marketPlayers)
            {
                await scorer.UpsertPlayerAsync(marketPlayer, league.CompetitionId, teamNames, ct);
                var score = await scorer.ScoreAsync(league.CompetitionId, marketPlayer.Id, marketPlayer.TeamId, scoringData, ct);
                dbContext.MarketScanResults.Add(MarketPlayerScorer.CreateResult(league.Id, marketPlayer, score, DateTimeOffset.UtcNow));
                totalScanned++;
            }

            var appUserIds = appUsersByLeague[league.Id];
            var squads = await dbContext.SquadMemberships
                .Where(m => m.LeagueId == league.Id && appUserIds.Contains(m.ManagerId))
                .Select(m => new { m.ManagerId, Player = m.Player! })
                .ToListAsync(ct);

            foreach (var (userId, player) in squads.Select(s => (s.ManagerId, s.Player)))
            {
                var score = await scorer.ScoreAsync(league.CompetitionId, player.Id, player.TeamId, scoringData, ct);

                dbContext.SquadPlayerScores.Add(new SquadPlayerScore
                {
                    UserId = userId,
                    LeagueId = league.Id,
                    PlayerId = player.Id,
                    MomentumScore = score.Momentum.MomentumScore,
                    LineupScore = score.LineupScore,
                    FixtureScore = score.FixtureScore,
                    OverallScore = score.OverallScore,
                    MarketValueChangeAbs = score.Momentum.TwoWeeks?.Abs,
                    MarketValueChangePercent = score.Momentum.TwoWeeks?.Percent,
                    ScannedAt = DateTimeOffset.UtcNow,
                });
                totalSquadScored++;
            }
        }

        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Transfermarkt-Scan fertig: {LeagueCount} Ligen geprüft, {PlayerCount} Marktspieler bewertet, {SquadCount} eigene Kaderspieler bewertet.",
            activeLeagues.Count, totalScanned, totalSquadScored);
    }

    /// <summary>Einmal je Prozess: Ergebnis und Felder der Tabelle loggen.</summary>
    private static int _teamFieldsLogged;

    /// <summary>
    /// Vereine mit Wappen aus der ohnehin geladenen Tabelle (kein zusätzlicher Kickbase-Aufruf).
    /// Liefert Kickbase das Feld nicht, bleibt ImageUrl null und die Feldnamen landen einmal im Log.
    /// </summary>
    private async Task UpsertTeamsAsync(string competitionId, IReadOnlyList<KickbaseTeamDto> table, CancellationToken ct)
    {
        var ids = table.Select(t => t.Id).ToList();
        var existing = await dbContext.Teams.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var now = DateTimeOffset.UtcNow;
        var withCrest = 0;

        foreach (var entry in table)
        {
            if (!existing.TryGetValue(entry.Id, out var team))
            {
                team = new Team { Id = entry.Id, CompetitionId = competitionId, Name = entry.Name };
                dbContext.Teams.Add(team);
                existing[entry.Id] = team;
            }

            var imageUrl = TeamCrestUrl.From(entry.ImagePath) ?? TeamCrestUrl.ForTeam(entry.Id);
            team.CompetitionId = competitionId;
            team.Name = entry.Name;
            team.ImageUrl = imageUrl ?? team.ImageUrl;
            team.UpdatedAt = now;
            if (imageUrl is not null)
            {
                withCrest++;
            }
        }

        // Einmal je Prozess, damit sich nach dem Deploy prüfen lässt, ob "tim" wirklich kommt.
        if (table.Count > 0 && Interlocked.Exchange(ref _teamFieldsLogged, 1) == 0)
        {
            var sample = table.FirstOrDefault(t => TeamCrestUrl.From(t.ImagePath) is null) ?? table[0];
            var fields = new[] { "tid", "tn", "cpl" }
                .Concat(sample.ImagePath is null ? [] : ["tim"])
                .Concat(sample.OtherFields?.Keys ?? Enumerable.Empty<string>());
            logger.Log(
                withCrest == table.Count ? LogLevel.Information : LogLevel.Warning,
                "Wappen: {WithCrest} von {Count} Vereinen mit Bild (Beispiel tim = {ImagePath}, sonst über die Id), Felder der Tabelle: {Fields}",
                withCrest, table.Count, sample.ImagePath ?? "fehlt", string.Join(", ", fields));
        }
    }

    private async Task WriteTeamFixturesAsync(
        string competitionId,
        List<FixtureMatch> flatMatches,
        Dictionary<string, int> placements,
        Dictionary<string, string> teamNames,
        CancellationToken ct)
    {
        var oldFixtures = await dbContext.TeamFixtures.Where(f => f.CompetitionId == competitionId).ToListAsync(ct);
        dbContext.TeamFixtures.RemoveRange(oldFixtures);

        var now = DateTimeOffset.UtcNow;
        foreach (var teamId in placements.Keys)
        {
            var upcoming = FixtureDifficultyCalculator.ComputeUpcomingFixtures(teamId, flatMatches, now, placements);
            foreach (var fixture in upcoming)
            {
                dbContext.TeamFixtures.Add(new TeamFixture
                {
                    CompetitionId = competitionId,
                    TeamId = teamId,
                    MatchdayNumber = fixture.Day,
                    OpponentTeamId = fixture.OpponentTeamId,
                    OpponentTeamName = teamNames.GetValueOrDefault(fixture.OpponentTeamId),
                    IsHome = fixture.IsHome,
                    DifficultyTier = fixture.DifficultyTier,
                });
            }
        }
    }
}
