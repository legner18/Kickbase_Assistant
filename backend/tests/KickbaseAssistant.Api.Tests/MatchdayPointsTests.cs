using System.Net;
using System.Security.Claims;
using System.Text.Json;
using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Api.Tests;

/// <summary>
/// Spieltagspunkte gegen die echte Datenbank und ein nachgebautes Kickbase: der Abgleich des Workers, die
/// Spielerseite und die Startelf-Quote. Jeder Test läuft in einer Transaktion, die nie abgeschlossen wird.
/// </summary>
[Collection(ApiCollection.Name)]
public class MatchdayPointsTests(ApiFixture api) : IAsyncLifetime
{
    private const string LeagueId = ApiFixture.LeagueId;
    private const string Current = "42";
    private const string LastYear = "34";

    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private readonly StubKickbase _kickbase = new();
    private AppDbContext _db = null!;

    // Im Kader von league1 stehen p1 bis p3, Verein t1.
    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is null)
        {
            _db = api.CreateDbContext();
            await _db.Database.BeginTransactionAsync();
            await _db.Players.ExecuteUpdateAsync(players => players.SetProperty(player => player.CompetitionId, 1));
        }
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task Night_OneBrokenPlayer_DoesNotCostTheOthersTheirPoints()
    {
        Kickbase("p1", Season(new string('9', 30), "2026/2027", Played(1, 10, 90))); // passt nicht in die Datenbank
        Kickbase("p3", Season(Current, "2026/2027", Played(1, 30, 90)));

        await Service().SyncAllAsync(default);

        Assert.Equal(["p1", "p2", "p3"], AskedPlayers()); // p2 kennt Kickbase nicht
        Assert.Equal([("p3", Current, 1, 30, 90)], await StoredAsync());
    }

    [DatabaseFact]
    public async Task Night_DoubledMatchday_IsStoredOnce()
    {
        Kickbase("p1",
            Season(Current, "2026/2027", Played(1, 60, 70), NotPlayed(1), NotPlayed(2)),
            Season(LastYear, "2025/2026", NotPlayed(20), Played(20, 50, 45)));

        await Service().SyncAllAsync(default);

        Assert.Equal([("p1", LastYear, 20, 50, 45), ("p1", Current, 1, 60, 70), ("p1", Current, 2, 0, 0)], await StoredAsync());
        Assert.Equal([1], await _db.PlayerMatchdayPerformances.Where(row => row.StartedInLineup).Select(row => row.MatchdayNumber).ToListAsync());
    }

    [DatabaseFact]
    public async Task Night_AsksForSquadsMarketAndEveryoneWhoPlayed_ButNobodyElse()
    {
        _db.Leagues.Add(new League { Id = "alt", Name = "Verlassen", CompetitionId = "1", IsActive = false });
        AddPlayer("a-verkauft");
        AddPlayer("b-markt");
        AddPlayer("c-liga-verlassen", lastSeenAt: _now.AddDays(-20));
        AddPlayer("d-alte-liga");
        AddPlayer("e-unbeteiligt");
        AddPlayer("f-ohne-wettbewerb", competitionId: 0);
        AddPlayer("g-anderer-wettbewerb", competitionId: 3);
        Store("a-verkauft", Current, 1, 10, 90);
        Store("c-liga-verlassen", Current, 1, 10, 90);
        Store("g-anderer-wettbewerb", "45", 1, 10, 90);
        _db.MarketScanResults.AddRange(Listing(LeagueId, "b-markt"), Listing("alt", "e-unbeteiligt"));
        _db.SquadMemberships.AddRange(Squad("alt", "d-alte-liga"), Squad(LeagueId, "f-ohne-wettbewerb"));
        AddPlayer("h-hat-gespielt");
        _db.LiveMatches.Add(new LiveMatch { Id = "nacht", CompetitionId = "1", KickoffAt = _now.AddDays(-9), Status = LiveMatchStatus.Finished, HomeTeamId = "t9", AwayTeamId = "t8" });
        _db.LiveMatchPlayers.Add(new LiveMatchPlayer { MatchId = "nacht", TeamId = "t9", PlayerId = "h-hat-gespielt", PlayerName = "h", Points = 50 });
        await _db.SaveChangesAsync();

        await Service().SyncAllAsync(default);

        Assert.Equal(["p1", "p2", "p3", "a-verkauft", "b-markt", "h-hat-gespielt"], AskedPlayers());
    }

    [DatabaseFact]
    public async Task Night_RefreshesTheCurrentSeason_AndDropsTheOneOfTheOldCompetition()
    {
        Store("p1", "43", 1, 0, 0);
        Store("p1", Current, 1, 50, 90);
        Store("p1", Current, 2, 0, 0);
        Store("p1", LastYear, 1, 11, 90);
        await _db.SaveChangesAsync();
        Kickbase("p1",
            Season("43", "2026/2027", NotPlayed(1)),
            Season(Current, "2026/2027", Played(1, 47, 90), Played(2, 85, 12), NotPlayed(3)),
            Season(LastYear, "2025/2026", Played(1, 99, 90), Played(2, 99, 90)));

        await Service().SyncAllAsync(default);

        Assert.Equal(
            [("p1", LastYear, 1, 11, 90), ("p1", Current, 1, 47, 90), ("p1", Current, 2, 85, 12), ("p1", Current, 3, 0, 0)],
            await StoredAsync());
    }

    [DatabaseTheory]
    [InlineData(HttpStatusCode.TooManyRequests, 1)] // geblockt: sofort aufhören
    [InlineData(HttpStatusCode.ServiceUnavailable, 3)] // ein Aussetzer wäre egal, drei in Folge nicht
    [InlineData(HttpStatusCode.InternalServerError, 10)] // kann am Spieler liegen, bei zehn in Folge nicht mehr
    public async Task Night_StopsAsking_WhenItIsNotAboutThePlayer(HttpStatusCode status, int requests)
    {
        await AddSquadPlayersAsync(12);
        foreach (var playerId in await _db.Players.Select(player => player.Id).ToListAsync())
        {
            _kickbase.Failures[PathOf(playerId)] = status;
        }

        await Service().SyncAllAsync(default);

        Assert.Equal(requests, _kickbase.Reads.Count);
    }

    [DatabaseFact]
    public async Task Night_KeepsAsking_WhenEveryFewPlayersOneWorks()
    {
        await AddSquadPlayersAsync(21); // mit p1 bis p3 sind es 24
        Kickbase("x05", Season(Current, "2026/2027", Played(1, 10, 90)));
        Kickbase("x14", Season(Current, "2026/2027", Played(1, 20, 90)));

        await Service().SyncAllAsync(default);

        Assert.Equal(24, _kickbase.Reads.Count);
    }

    [DatabaseFact]
    public async Task Night_WithoutUsableAccount_StopsAtOnce()
    {
        _kickbase.Unreachable = new KickbaseAccountUnavailableException("Passwort abgelehnt");

        await Service().SyncAllAsync(default);

        Assert.Single(_kickbase.Reads);
    }

    [DatabaseFact]
    public async Task AfterTheMatch_AsksOnlyForPlayersWhoseMatchdayIsEmpty()
    {
        AddPlayer("fremd");
        AddMatch("heute", 14, _now.AddHours(-3), LiveMatchStatus.Finished, ("p1", 85), ("p2", 40), ("p3", 0), ("fremd", 99));
        AddMatch("läuft", 14, _now.AddHours(-1), LiveMatchStatus.Live, ("p3", 20));
        AddMatch("letzte-woche", 13, _now.AddDays(-7), LiveMatchStatus.Finished, ("p3", 33));
        Store("p1", LastYear, 14, 70, 90); // derselbe Spieltag, aber ein Jahr davor
        Store("p1", Current, 14, 0, 0);
        Store("p2", Current, 14, 40, 90);
        await _db.SaveChangesAsync();
        Kickbase("p1", Season(Current, "2026/2027", Played(14, 88, 90)));

        await Service().SyncFinishedMatchesAsync(default);
        await Service().SyncFinishedMatchesAsync(default); // jetzt ist alles da

        Assert.Equal(["p1"], AskedPlayers());
        Assert.Contains(("p1", Current, 14, 88, 90), await StoredAsync());
    }

    [DatabaseFact]
    public async Task AfterTheMatch_AsksOncePerMatch_WhileKickbaseIsStillCounting()
    {
        AddPlayer("x1");
        _db.SquadMemberships.Add(Squad(LeagueId, "x1"));
        AddMatch("früh", 14, _now.AddHours(-5), LiveMatchStatus.Finished, ("p1", 85), ("p2", 40), ("p3", 12));
        AddMatch("spät", 14, _now.AddHours(-2), LiveMatchStatus.Finished, ("x1", 7));
        await _db.SaveChangesAsync();
        foreach (var playerId in new[] { "p1", "p2", "p3", "x1" })
        {
            Kickbase(playerId, Season(Current, "2026/2027", NotPlayed(14)));
        }

        await Service().SyncFinishedMatchesAsync(default);

        Assert.Equal(2, _kickbase.Reads.Count);
        Assert.Contains(PathOf("x1"), _kickbase.Reads);
    }

    [DatabaseFact]
    public async Task AfterTheMatch_WithoutFinishedMatch_AsksNothing()
    {
        await Service().SyncFinishedMatchesAsync(default);

        Assert.Empty(_kickbase.Reads);
    }

    [DatabaseFact]
    public async Task PlayerPage_AsksKickbase_WhenAMatchWithPointsIsMissing()
    {
        Store("p1", Current, 1, 60, 90);
        Store("p1", Current, 2, 0, 0);
        AddMatch("m1", 1, _now.AddDays(-8), LiveMatchStatus.Finished, ("p1", 60));
        await _db.SaveChangesAsync();
        Kickbase("p1", Season(Current, "2026/2027", Played(1, 61, 90), Played(2, 85, 64)));

        Assert.Equal([(1, 60, 90), (2, 0, 0)], await PlayerPageAsync("p1")); // ein Spieltag ohne Einsatz fehlt nicht
        Assert.DoesNotContain(PathOf("p1"), _kickbase.Reads);

        AddMatch("m2", 2, _now.AddDays(-1), LiveMatchStatus.Finished, ("p1", 83));
        await _db.SaveChangesAsync();

        Assert.Equal([(1, 61, 90), (2, 85, 64)], await PlayerPageAsync("p1"));

    }

    [DatabaseFact]
    public async Task PlayerPage_KeepsTheStoredPoints_AndDoesNotKeepWaiting_WhenKickbaseIsDown()
    {
        Store("p1", Current, 1, 60, 90);
        Store("p1", Current, 2, 0, 0);
        AddMatch("m2", 2, _now.AddDays(-1), LiveMatchStatus.Finished, ("p1", 83));
        await _db.SaveChangesAsync();
        _kickbase.Failures[PathOf("p1")] = HttpStatusCode.ServiceUnavailable;
        using var cache = new MemoryCache(new MemoryCacheOptions());

        Assert.Equal([(1, 60, 90), (2, 0, 0)], await PlayerPageAsync("p1", cache));
        Assert.Equal([(1, 60, 90), (2, 0, 0)], await PlayerPageAsync("p1", cache));

        Assert.Single(_kickbase.Reads, PathOf("p1"));
    }

    [DatabaseFact]
    public async Task PlayerPage_OfAPlayerNobodyStored_ShowsKickbasesCurrentSeason()
    {
        Kickbase("p2",
            Season("43", "2026/2027", NotPlayed(1)),
            Season(Current, "2026/2027", Played(1, 10, 90), NotPlayed(2), Played(2, 20, 30)),
            Season(LastYear, "2025/2026", Played(34, 99, 90)));

        Assert.Equal([(1, 10, 90), (2, 20, 30)], await PlayerPageAsync("p2"));
    }

    [DatabaseFact]
    public async Task StartingQuota_CountsOnlyWhatTheClubHasPlayed()
    {
        var metrics = new PlayerMetricsService(_db);
        Store("p1", Current, 1, 80, 90);
        Store("p1", Current, 2, 40, 75);
        Store("p1", Current, 3, 10, 30); // eingewechselt
        Store("p1", Current, 4, 0, 0); // nicht dabei
        Store("p1", Current, 5, 0, 0); // dabei, aber die Punkte fehlen noch
        Store("p1", Current, 6, 0, 0); // kommt erst noch
        Store("p2", Current, 6, 0, 0);
        for (var matchday = 1; matchday <= 5; matchday++)
        {
            AddMatch($"m{matchday}", matchday, _now.AddDays(-7 * (6 - matchday)), LiveMatchStatus.Finished, ("p1", matchday is 4 ? 0 : 50));
        }

        AddMatch("m6", 6, _now.AddDays(1), LiveMatchStatus.NotStarted);
        AddMatch("andere", 6, _now.AddHours(-4), LiveMatchStatus.Finished, homeTeamId: "t8");
        await _db.SaveChangesAsync();

        Assert.Equal(0.5, (await metrics.ComputeMatchdayMetricsAsync("p1", default))!.StartingXiQuota); // 2 von 4
        Assert.Null((await metrics.ComputeMatchdayMetricsAsync("p2", default))!.StartingXiQuota); // noch nichts gespielt
    }

    private MatchdayPointsSyncService Service() =>
        new(new KickbaseApiClient(_kickbase), _db, TimeProvider.System, NullLogger<MatchdayPointsSyncService>.Instance);

    private async Task<IReadOnlyList<(int Matchday, int Points, int Minutes)>> PlayerPageAsync(string playerId)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        return await PlayerPageAsync(playerId, cache);
    }

    private async Task<IReadOnlyList<(int Matchday, int Points, int Minutes)>> PlayerPageAsync(string playerId, IMemoryCache cache)
    {
        var client = new KickbaseApiClient(_kickbase);
        var controller = new LeagueDetailsController(
            _db, new MarketValueHistoryService(client, _db, cache, NullLogger<MarketValueHistoryService>.Instance), client, cache,
            NullLogger<LeagueDetailsController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionAuthDefaults.UserIdClaim, ApiFixture.AdminId)])),
                },
            },
        };
        var answer = Assert.IsType<OkObjectResult>(await controller.GetPlayerDetails(LeagueId, playerId, default)).Value;
        return [.. JsonSerializer.SerializeToElement(answer, ApiFixture.Json).GetProperty("performance").EnumerateArray()
            .Select(m => (m.GetProperty("matchdayNumber").GetInt32(), m.GetProperty("points").GetInt32(), m.GetProperty("minutesPlayed").GetInt32()))];
    }

    private async Task<IReadOnlyList<(string PlayerId, string SeasonId, int Matchday, int Points, int Minutes)>> StoredAsync() =>
        [.. (await _db.PlayerMatchdayPerformances.AsNoTracking()
                .OrderBy(row => row.PlayerId).ThenBy(row => row.SeasonId).ThenBy(row => row.MatchdayNumber)
                .ToListAsync())
            .Select(row => (row.PlayerId, row.SeasonId, row.MatchdayNumber, row.Points, row.MinutesPlayed))];

    private IEnumerable<string> AskedPlayers() => _kickbase.Reads.Select(path => path.Split('/')[5]);

    private static string PathOf(string playerId) => $"/v4/competitions/1/players/{playerId}/performance";

    private void Kickbase(string playerId, params object[] seasons) =>
        _kickbase.Answers[PathOf(playerId)] = JsonSerializer.Serialize(new { it = seasons });

    private static object Season(string id, string label, params object[] matchdays) => new { sid = id, ti = label, ph = matchdays };

    private static object Played(int day, int points, int minutes) => new { day, p = points, mp = $"{minutes}'" };

    private static object NotPlayed(int day) => new { day };

    private void Store(string playerId, string seasonId, int matchday, int points, int minutes) =>
        _db.PlayerMatchdayPerformances.Add(new PlayerMatchdayPerformance
        {
            PlayerId = playerId, SeasonId = seasonId, MatchdayNumber = matchday, Points = points, MinutesPlayed = minutes, StartedInLineup = minutes >= 60,
        });

    private void AddPlayer(string id, DateTimeOffset? lastSeenAt = null, int competitionId = 1) =>
        _db.Players.Add(new Player { Id = id, Name = id, TeamId = "t9", CompetitionId = competitionId, LastSeenAt = lastSeenAt ?? _now });

    /// <summary>"x01", "x02" und so weiter im Kader von league1.</summary>
    private async Task AddSquadPlayersAsync(int count)
    {
        foreach (var playerId in Enumerable.Range(1, count).Select(number => $"x{number:00}"))
        {
            AddPlayer(playerId);
            _db.SquadMemberships.Add(Squad(LeagueId, playerId));
        }

        await _db.SaveChangesAsync();
    }

    private void AddMatch(string id, int matchday, DateTimeOffset kickoffAt, LiveMatchStatus status, params (string PlayerId, int Points)[] players) =>
        AddMatch(id, matchday, kickoffAt, status, "t1", players);

    private void AddMatch(
        string id, int matchday, DateTimeOffset kickoffAt, LiveMatchStatus status, string homeTeamId, params (string PlayerId, int Points)[] players) =>
        _db.LiveMatches.Add(new LiveMatch
        {
            Id = id, CompetitionId = "1", MatchdayNumber = matchday, KickoffAt = kickoffAt, Status = status, HomeTeamId = homeTeamId, AwayTeamId = "t7",
            Players = [.. players.Select(player => new LiveMatchPlayer
            {
                MatchId = id, TeamId = homeTeamId, PlayerId = player.PlayerId, PlayerName = player.PlayerId, Points = player.Points,
            })],
        });

    private MarketScanResult Listing(string leagueId, string playerId) => new()
    {
        LeagueId = leagueId, PlayerId = playerId, ScannedAt = _now, ExpiresAt = _now.AddDays(1),
    };

    private static SquadMembership Squad(string leagueId, string playerId) => new()
    {
        LeagueId = leagueId, ManagerId = "m9", ManagerName = "Ben", PlayerId = playerId,
    };
}
