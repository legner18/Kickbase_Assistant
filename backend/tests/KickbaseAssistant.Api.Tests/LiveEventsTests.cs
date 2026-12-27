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

/// <summary>Besondere Ereignisse in den Live-Listen, gegen die echte Datenbank in einer Transaktion ohne Abschluss.</summary>
[Collection(ApiCollection.Name)]
public class LiveEventsTests(ApiFixture api) : IAsyncLifetime
{
    private const string LeagueId = ApiFixture.LeagueId;

    private AppDbContext _db = null!;

    /// <summary>"p1" flog nach einer Vorlage vom Platz, bei "p2" sind noch keine Ereignisse geladen.</summary>
    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is not null)
        {
            return;
        }

        _db = api.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
        _db.LiveMatches.Add(new LiveMatch
        {
            Id = "le-m1", CompetitionId = "1", MatchdayNumber = 99, KickoffAt = DateTimeOffset.UtcNow.AddHours(-1),
            HomeTeamId = "t1", AwayTeamId = "t9", Status = LiveMatchStatus.Live, Minute = "50",
        });
        var sentOff = new LiveMatchPlayer
        {
            MatchId = "le-m1", TeamId = "t1", PlayerId = "p1", PlayerName = "Eins", Points = -20, EventKeys = [3],
            TimelineFetchedAt = DateTimeOffset.UtcNow,
        };
        sentOff.Events.Add(new LiveMatchPlayerEvent { EventId = "a", Title = "Torvorlage", Points = 30, Minute = 20 });
        sentOff.Events.Add(new LiveMatchPlayerEvent { EventId = "b", Title = "Rote Karte", Points = -50, Minute = 40 });
        _db.LiveMatchPlayers.AddRange(sentOff, new LiveMatchPlayer { MatchId = "le-m1", TeamId = "t1", PlayerId = "p2", PlayerName = "Zwei", Points = 5 });
        _db.LiveManagerScores.Add(new LiveManagerScore
        {
            LeagueId = LeagueId, ManagerId = ApiFixture.AdminId, ManagerName = "Anna Admin", MatchdayNumber = 99,
            Players =
            [
                new LiveManagerPlayer { PlayerId = "p1", PlayerName = "Eins", TeamId = "t1", MatchId = "le-m1", InLineup = true },
                new LiveManagerPlayer { PlayerId = "p2", PlayerName = "Zwei", TeamId = "t1", MatchId = "le-m1", InLineup = true },
            ],
        });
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
    public async Task ManagerList_ShowsSpecialEvents()
    {
        var result = await new LiveProjectionController(_db, new PointsForecastService(_db, TimeProvider.System)) { ControllerContext = SignedIn() }.Get(LeagueId, default);

        AssertEvents(Body(result).GetProperty("managers").EnumerateArray().Single().GetProperty("players"));
    }

    /// <summary>"p1" ist vom Platz geflogen; "p2" spielt erst weiter und wird dann ausgewechselt.</summary>
    [DatabaseFact]
    public async Task ManagerList_ExpectsNothingMoreFromPlayersWhoLeftThePitch()
    {
        var before = await RemainingAsync();
        Assert.Equal(("p1", 0.0, -20), before[0]);
        Assert.InRange(before[1].Item2, 35, 45); // 40 Minuten eines Abwehrspielers, der sonst um die 90 Punkte holt

        (await _db.LiveMatchPlayers.SingleAsync(player => player.MatchId == "le-m1" && player.PlayerId == "p2")).EventKeys = [8, 9];
        await _db.SaveChangesAsync();

        Assert.Equal([("p1", 0.0, -20), ("p2", 0.0, 5)], await RemainingAsync());
    }

    private async Task<List<(string, double, int)>> RemainingAsync()
    {
        var result = await new LiveProjectionController(_db, new PointsForecastService(_db, TimeProvider.System)) { ControllerContext = SignedIn() }.Get(LeagueId, default);
        return Body(result).GetProperty("managers").EnumerateArray().Single().GetProperty("players").EnumerateArray()
            .Select(player => (
                player.GetProperty("playerId").GetString()!,
                player.GetProperty("expectedRemaining").GetDouble(),
                player.GetProperty("projectedPoints").GetInt32()))
            .OrderBy(player => player.Item1)
            .ToList();
    }

    [DatabaseFact]
    public async Task MatchList_ShowsSpecialEvents()
    {
        var result = await new LiveMatchesController(_db) { ControllerContext = SignedIn() }.GetTeamPoints(LeagueId, "le-m1", "t1", default);

        AssertEvents(Body(result).GetProperty("players"));
    }

    private static void AssertEvents(JsonElement players)
    {
        var byId = players.EnumerateArray().ToDictionary(player => player.GetProperty("playerId").GetString()!);
        Assert.Equal("Red", byId["p1"].GetProperty("sentOff").GetString());
        Assert.Equal([3], byId["p1"].GetProperty("eventKeys").EnumerateArray().Select(key => key.GetInt32()));
        Assert.True(byId["p1"].GetProperty("hasTimeline").GetBoolean());
        Assert.Equal(JsonValueKind.Null, byId["p2"].GetProperty("sentOff").ValueKind);
        Assert.False(byId["p2"].GetProperty("hasTimeline").GetBoolean());
    }

    private static JsonElement Body(ActionResult result) =>
        JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(result).Value, ApiFixture.Json);

    private static ControllerContext SignedIn()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionAuthDefaults.UserIdClaim, ApiFixture.AdminId)]));
        return new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };
    }
}
