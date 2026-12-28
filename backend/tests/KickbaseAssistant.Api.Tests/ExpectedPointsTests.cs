using System.Security.Claims;
using System.Text.Json;
using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Tests;

/// <summary>
/// Erwartete Punkte in Aufstellung, Dreamteam, Verkaufsplaner und Live-Hochrechnung, gegen die echte
/// Datenbank in einer Transaktion ohne Abschluss.
/// </summary>
[Collection(ApiCollection.Name)]
public class ExpectedPointsTests(ApiFixture api) : IAsyncLifetime
{
    private const string LeagueId = ApiFixture.LeagueId;

    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private AppDbContext _db = null!;

    private PointsForecastService Forecasts => new(_db, TimeProvider.System);

    /// <summary>
    /// Zu p1 (TW), p2 (ABW) und p3 (MF) aus ApiFixture kommen neun Spieler, damit eine Elf und ein
    /// Ersatztorwart da sind. Jeder ist 2 Mio. wert.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is not null)
        {
            return;
        }

        _db = api.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
        var index = 0;
        foreach (var position in new[] { 1, 2, 2, 3, 3, 3, 4, 4, 4 })
        {
            var id = $"ep{index++}";
            _db.Players.Add(new Player { Id = id, Name = id, TeamId = "t1", Position = position, LastSeenAt = _now });
            _db.SquadMemberships.Add(new SquadMembership
            {
                LeagueId = LeagueId, ManagerId = ApiFixture.AdminId, ManagerName = "Anna Admin", PlayerId = id,
            });
        }

        await _db.SaveChangesAsync();
        await _db.Players.ExecuteUpdateAsync(players => players
            .SetProperty(player => player.CompetitionId, 1)
            .SetProperty(player => player.MarketValue, 2_000_000));

        // p1 "voraussichtlich", p2 "unsicher"; für p3 ist die Prognose fünf Tage alt und zählt nicht mehr.
        Predict("p1", StartingChance.Expected, LineupStatus.Starting, hoursAgo: 1);
        Predict("p1", StartingChance.RuledOut, LineupStatus.Out, hoursAgo: 9);
        Predict("p2", StartingChance.Uncertain, LineupStatus.Bench, hoursAgo: 1);
        Predict("p3", StartingChance.Certain, LineupStatus.Starting, hoursAgo: 120);
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task Forecast_IsTheSameOnEveryPage()
    {
        _db.LiveMatches.Add(new LiveMatch
        {
            Id = "ep-m1", CompetitionId = "1", MatchdayNumber = 99, KickoffAt = _now.AddHours(3), HomeTeamId = "t1", AwayTeamId = "t9",
        });
        _db.LiveManagerScores.Add(new LiveManagerScore
        {
            LeagueId = LeagueId, ManagerId = ApiFixture.AdminId, ManagerName = "Anna Admin", MatchdayNumber = 99, PointsCounted = true,
            Players = [.. new[] { "p1", "p2", "p3", "ep1" }.Select(id => new LiveManagerPlayer
            {
                PlayerId = id, PlayerName = id, TeamId = "t1", MatchId = "ep-m1", InLineup = true,
            })],
        });
        await _db.SaveChangesAsync();

        var lineup = Body(await new LineupController(_db, Forecasts) { ControllerContext = SignedIn() }.Get(LeagueId, default));
        var sellPlan = Body(await new SellPlanController(_db, Forecasts) { ControllerContext = SignedIn() }.Get(LeagueId, default));
        var dreamTeam = Body(await new DreamTeamController(_db, Forecasts) { ControllerContext = SignedIn() }
            .Get(LeagueId, "3-4-3", null, true, default));
        var live = Body(await new LiveProjectionController(_db, Forecasts) { ControllerContext = SignedIn() }.Get(LeagueId, default))
            .GetProperty("managers")[0];

        var points = new List<string>();
        foreach (var (page, players, expectedPoints) in new[]
        {
            ("Aufstellung", lineup.GetProperty("players"), "weightedPoints"),
            ("Verkaufsplaner", sellPlan.GetProperty("candidates"), "weightedPoints"),
            ("Dreamteam", dreamTeam.GetProperty("players"), "expectedPoints"),
            ("Live", live.GetProperty("players"), "expectedRemaining"),
        })
        {
            var byId = players.EnumerateArray().ToDictionary(player => player.GetProperty("playerId").GetString()!);
            // Ohne aktuelle Prognose zählen die letzten Spiele; p3 und ep1 haben keine.
            foreach (var (playerId, expected) in new[] { ("p1", 0.8), ("p2", 0.4), ("p3", 0.08), ("ep1", 0.08) })
            {
                Assert.True(byId.TryGetValue(playerId, out var player), $"{page}: {playerId} fehlt");
                Assert.Equal((page, playerId, expected), (page, playerId, player.GetProperty("startProbability").GetDouble()));
            }

            points.Add(string.Join(" ", new[] { "p1", "p2", "p3", "ep1" }.Select(id => Math.Round(byId[id].GetProperty(expectedPoints).GetDouble()))));
        }

        Assert.Single(points.Distinct());
        Assert.InRange(live.GetProperty("projectedPoints").GetInt32(), 120, 180);
    }

    [DatabaseFact]
    public async Task DreamTeam_TakesTheOwnSquadAndCanBeEmptied()
    {
        // Gehört einem anderen Manager und wäre der beste Stürmer.
        _db.Players.Add(new Player { Id = "fremd", Name = "fremd", TeamId = "t1", Position = 4, CompetitionId = 1, AveragePoints = 500, LastSeenAt = _now });
        _db.SquadMemberships.Add(new SquadMembership { LeagueId = LeagueId, ManagerId = "x9", ManagerName = "Xaver", PlayerId = "fremd" });
        await _db.SaveChangesAsync();
        var controller = new DreamTeamController(_db, Forecasts) { ControllerContext = SignedIn() };

        foreach (var chosen in new[] { "5-3-2", "3-4-3" })
        {
            Assert.Equal(chosen, Body(await controller.GetOwnSquad(LeagueId, chosen, default)).GetProperty("formation").GetString());
        }

        Assert.IsType<BadRequestObjectResult>(await controller.GetOwnSquad(LeagueId, "9-9-9", default));

        var own = Body(await controller.GetOwnSquad(LeagueId, null, default));
        var formation = own.GetProperty("formation").GetString();
        var ids = own.GetProperty("slots").EnumerateArray().Select(slot => slot.GetProperty("playerId").GetString()).ToList();
        Assert.Equal((11, "p1", false), (ids.Count, ids[0], ids.Contains("fremd")));

        // So, wie die App sie schickt, lassen sich beide Stände speichern und wieder laden.
        Body(await controller.SavePlan(LeagueId, new(formation, null, false, false, ids), default));
        Assert.Equal(ids, Slots(Body(await controller.GetPlan(LeagueId, default))));
        Body(await controller.SavePlan(LeagueId, new(formation, null, false, false, new string?[11]), default));
        Assert.Equal(new string?[11], Slots(Body(await controller.GetPlan(LeagueId, default))));

        static IEnumerable<string?> Slots(JsonElement plan) => plan.GetProperty("slots").EnumerateArray()
            .Select(slot => slot.ValueKind == JsonValueKind.Null ? null : slot.GetProperty("playerId").GetString());
    }

    [DatabaseFact]
    public async Task PlayerPage_LinksToTheLineupOfTheTeam()
    {
        await _db.Players.Where(player => player.Id == "p1").ExecuteUpdateAsync(players => players.SetProperty(player => player.TeamName, "Dortmund"));
        _db.ChangeTracker.Clear();
        var controller = new PlayersController(_db, new PlayerMetricsService(_db), Forecasts) { ControllerContext = SignedIn() };

        var known = Body(await controller.GetDetail("p1", default)).GetProperty("ligaInsiderLineupUrl");
        var unknown = Body(await controller.GetDetail("ep1", default)).GetProperty("ligaInsiderLineupUrl");

        Assert.Equal(("https://www.ligainsider.de/borussia-dortmund/14/", JsonValueKind.Null), (known.GetString(), unknown.ValueKind));
    }

    [DatabaseFact]
    public async Task SellPlan_SellsTheBenchInsteadOfTheEleven()
    {
        _db.LeagueBalanceStatuses.RemoveRange(await _db.LeagueBalanceStatuses.ToListAsync());
        _db.LeagueBalanceStatuses.Add(new LeagueBalanceStatus
        {
            UserId = ApiFixture.AdminId, LeagueId = LeagueId, Balance = -1_000_000, NextKickoffAt = _now.AddDays(1), UpdatedAt = _now,
        });
        // Vom Ersatztorwart sind mehr Punkte zu erwarten als von den Feldspielern, er sitzt aber hinter p1.
        Predict("ep0", StartingChance.Uncertain, LineupStatus.Doubtful, hoursAgo: 1);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var plan = Body(await new SellPlanController(_db, Forecasts) { ControllerContext = SignedIn() }.Get(LeagueId, default));

        var best = plan.GetProperty("combinations")[0];
        Assert.Equal(["ep0"], best.GetProperty("playerIds").EnumerateArray().Select(id => id.GetString()));
        Assert.Equal((0.0, 0), (best.GetProperty("lostExpectedPoints").GetDouble(), best.GetProperty("openSlots").GetInt32()));
    }

    /// <summary>Der Scan schreibt das Restprogramm nur alle paar Stunden; seitdem angepfiffene Spiele fehlen in der Antwort.</summary>
    [DatabaseFact]
    public async Task RemainingFixtures_LeaveOutMatchesThatHaveStarted()
    {
        foreach (var (matchday, status) in new[] { (14, LiveMatchStatus.Live), (15, LiveMatchStatus.NotStarted) })
        {
            _db.LiveMatches.Add(new LiveMatch
            {
                Id = $"ep-r{matchday}", CompetitionId = "1", MatchdayNumber = matchday, KickoffAt = _now, HomeTeamId = "t1", AwayTeamId = "t9", Status = status,
            });
        }

        foreach (var (teamId, matchday) in new[] { ("t1", 14), ("t1", 15), ("t1", 16), ("t8", 14) })
        {
            _db.TeamFixtures.Add(new TeamFixture { CompetitionId = "1", TeamId = teamId, MatchdayNumber = matchday, OpponentTeamId = "t9", DifficultyTier = 3 });
        }

        await _db.SaveChangesAsync();

        var fixtures = await _db.UpcomingFixtures("1").OrderBy(fixture => fixture.TeamId).ThenBy(fixture => fixture.MatchdayNumber)
            .Select(fixture => new { fixture.TeamId, fixture.MatchdayNumber }).ToListAsync();

        Assert.Equal([("t1", 15), ("t1", 16), ("t8", 14)], fixtures.Select(fixture => (fixture.TeamId, fixture.MatchdayNumber)));
    }

    private void Predict(string playerId, StartingChance? chance, LineupStatus status, int hoursAgo) =>
        _db.LineupPredictions.Add(new LineupPrediction
        {
            PlayerId = playerId, StartProbability = chance, Status = status, Source = "Test", ScrapedAt = _now.AddHours(-hoursAgo),
        });

    private static JsonElement Body(ActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, ApiFixture.Json);

    private static ControllerContext SignedIn()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionAuthDefaults.UserIdClaim, ApiFixture.AdminId)]));
        return new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };
    }
}
