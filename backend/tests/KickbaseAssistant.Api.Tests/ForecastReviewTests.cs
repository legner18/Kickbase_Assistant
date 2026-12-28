using System.Security.Claims;
using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Api.Tests;

/// <summary>Prognosen vor dem Anpfiff festhalten und nach dem Abpfiff mit den echten Punkten vergleichen.</summary>
[Collection(ApiCollection.Name)]
public class ForecastReviewTests(ApiFixture api) : IAsyncLifetime
{
    private const string Season = "42";
    private static readonly DateTimeOffset Kickoff = new(2027, 1, 8, 19, 30, 0, TimeSpan.Zero);

    private AppDbContext _db = null!;

    /// <summary>Heim "a" gegen Gast "b" am 15. Spieltag; "stamm" hat an den sechs davor gespielt.</summary>
    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is not null)
        {
            return;
        }

        _db = api.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
        _db.Leagues.Add(new League { Id = "fr", Name = "Prognose", CompetitionId = "78" });
        foreach (var (id, team) in new[] { ("stamm", "a"), ("bank", "a"), ("gast", "b") })
        {
            _db.Players.Add(new Player { Id = id, Name = id, TeamId = team, Position = 3, CompetitionId = 78, LastSeenAt = Kickoff.AddDays(-1) });
        }

        _db.Players.Add(new Player { Id = "weg", Name = "weg", TeamId = "a", Position = 3, CompetitionId = 78, LastSeenAt = Kickoff.AddDays(-60) });
        _db.SquadMemberships.Add(new SquadMembership { LeagueId = "fr", ManagerId = "ich", ManagerName = "Ich", PlayerId = "bank" });
        for (var day = 9; day <= 14; day++)
        {
            Played("stamm", day, day == 9 ? 900 : 100, 90);
        }

        _db.LiveMatches.AddRange(
            new LiveMatch { Id = "fr15", CompetitionId = "78", MatchdayNumber = 15, KickoffAt = Kickoff, HomeTeamId = "a", HomeTeamName = "Heim", AwayTeamId = "b", AwayTeamName = "Gast" },
            new LiveMatch { Id = "fr16", CompetitionId = "78", MatchdayNumber = 16, KickoffAt = Kickoff.AddDays(7), HomeTeamId = "b", AwayTeamId = "a" });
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
    public async Task Forecasts_AreSavedTheDayBeforeAndRefreshedUntilTheKickoff()
    {
        await SaveAsync(Kickoff.AddHours(-25));
        Assert.Empty(await StoredAsync());

        await SaveAsync(Kickoff.AddHours(-20));
        Assert.Equal(["bank", "gast", "stamm"], (await StoredAsync()).Select(row => row.PlayerId));

        // Zwischendurch bleibt sie stehen, kurz vor dem Anpfiff kommt die offizielle Startelf dazu.
        await SaveAsync(Kickoff.AddHours(-5));
        Assert.All(await StoredAsync(), row => Assert.Equal(Kickoff.AddHours(-20), row.ForecastAt));

        _db.LineupPredictions.Add(new LineupPrediction
        {
            PlayerId = "stamm", StartProbability = StartingChance.Unlikely, Source = LineupPrediction.OfficialStartingElevenSource, ScrapedAt = Kickoff.AddHours(-1),
        });
        await _db.SaveChangesAsync();
        await SaveAsync(Kickoff.AddMinutes(-30));
        var last = (await StoredAsync()).Single(row => row.PlayerId == "stamm");
        Assert.Equal((Kickoff.AddMinutes(-30), 0), (last.ForecastAt, last.LongChance));
        Assert.True(last.PointsIfLong > 0 && last.Low < last.High);

        await SaveAsync(Kickoff.AddMinutes(5));
        Assert.All(await StoredAsync(), row => Assert.Equal(Kickoff.AddMinutes(-30), row.ForecastAt));
    }

    [DatabaseFact]
    public async Task Review_ComparesWithTheRealPoints()
    {
        await SaveAsync(Kickoff.AddHours(-20));
        Assert.Null((await ReviewAsync()).Matchday);

        // "stamm" steht schon in den Spieltagspunkten, "gast" erst in der Spielansicht.
        var match = await _db.LiveMatches.SingleAsync(row => row.Id == "fr15");
        (match.Status, match.HomeGoals, match.AwayGoals) = (LiveMatchStatus.Finished, 1, 0);
        Played("stamm", 15, 180, 90);
        _db.LiveMatchPlayers.Add(new LiveMatchPlayer { MatchId = "fr15", TeamId = "b", PlayerId = "gast", PlayerName = "gast", Points = 12 });
        _db.LiveMatchPlayers.Add(new LiveMatchPlayer { MatchId = "fr15", TeamId = "a", PlayerId = "stamm", PlayerName = "stamm", Points = 170 });
        await _db.SaveChangesAsync();

        var review = await ReviewAsync();

        Assert.Equal(15, review.Matchday);
        Assert.Equal([15], review.Matchdays.Select(row => row.MatchdayNumber));
        Assert.Equal([("stamm", 180, 90, true), ("gast", 12, null, false), ("bank", 0, 0, false)],
            review.Players.Select(player => (player.PlayerId, player.Points, player.Minutes, player.PlayedLong)));
        Assert.Equal(("Heim", "Gast"), (review.Players[0].TeamName, review.Players[1].TeamName));
        Assert.Equal(["bank"], review.Players.Where(player => player.IsMine).Select(player => player.PlayerId));

        // Verglichen wird nur "stamm"; der Schnitt nimmt die letzten fünf Einsätze, also ohne die 900.
        Assert.Equal((1, 80), (review.Overall.ComparedPlayers, review.Overall.SimpleError));
        Assert.Equal(180 - review.Players[0].PointsIfPlaying, review.Overall.Bias!.Value, 6);
    }

    private Task SaveAsync(DateTimeOffset now)
    {
        var time = new FixedTime(now);
        return new ForecastHistoryService(_db, new PointsForecastService(_db, time), time, NullLogger<ForecastHistoryService>.Instance).SaveUpcomingAsync(default);
    }

    private async Task<ForecastReviewController.Review> ReviewAsync()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionAuthDefaults.UserIdClaim, "ich")]));
        var controller = new ForecastReviewController(_db, new ForecastReviewService(_db))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } },
        };
        return (await controller.Get("fr", default)).Value!;
    }

    private Task<List<MatchForecast>> StoredAsync() => _db.MatchForecasts.AsNoTracking().OrderBy(row => row.PlayerId).ToListAsync();

    private void Played(string playerId, int matchday, int points, int minutes) =>
        _db.PlayerMatchdayPerformances.Add(new PlayerMatchdayPerformance
        {
            PlayerId = playerId, SeasonId = Season, MatchdayNumber = matchday, Points = points, MinutesPlayed = minutes, StartedInLineup = minutes >= 60,
        });
}
