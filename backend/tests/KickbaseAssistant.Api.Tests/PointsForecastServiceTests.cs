using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;

namespace KickbaseAssistant.Api.Tests;

/// <summary>Was der Dienst aus der Datenbank zusammenträgt, gegen eine echte in einer Transaktion ohne Abschluss.</summary>
[Collection(ApiCollection.Name)]
public class PointsForecastServiceTests(ApiFixture api) : IAsyncLifetime
{
    // Heim ist "a", nächstes Spiel am 7. Spieltag; davor fünf beendete Spiele (das vom 6. fällt aus).
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Kickoff = Now.AddDays(1);

    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is not null)
        {
            return;
        }

        _db = api.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
        foreach (var (id, team) in new[] { ("f1", "a"), ("f2", "a"), ("f3", "a"), ("f4", "b") })
        {
            _db.Players.Add(new Player { Id = id, Name = id, TeamId = team, Position = 4, CompetitionId = 77, LastSeenAt = Now });
        }

        for (var day = 1; day <= 5; day++)
        {
            _db.LiveMatches.Add(new LiveMatch
            {
                Id = $"pf{day}", CompetitionId = "77", MatchdayNumber = day, KickoffAt = Kickoff.AddDays(-7 * (7 - day)), Status = LiveMatchStatus.Finished,
                HomeTeamId = "a", AwayTeamId = "b", HomeGoals = 1, AwayGoals = 1,
            });
            Played("f1", "42", day, 100, 90);
            Played("f2", "42", day, 20, 15);
        }

        _db.LiveMatches.Add(new LiveMatch
        {
            Id = "pf7", CompetitionId = "77", MatchdayNumber = 7, KickoffAt = Kickoff, HomeTeamId = "a", HomeTeamName = "Heim", AwayTeamId = "b", AwayTeamName = "Gast",
        });
        Played("f1", "34", 1, 400, 90);
        Played("f1", "34", 2, 400, 10); // kurz: zählt nicht für die Vorsaison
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
    public async Task Forecast_KnowsFormMatchAndChance()
    {
        var forecasts = await ForecastAsync();

        var starter = forecasts["f1"];
        Assert.Equal(new ForecastMatch(7, Kickoff, "Gast", true, false), starter.Match);
        Assert.Equal((0.86, 0.08, 0.03), (starter.Points.Chance.Long, forecasts["f2"].Points.Chance.Long, forecasts["f3"].Points.Chance.Long));

        // Vorsaison (400 + 6 × 97) / 7 = 140,3 zählt wie neun Spiele, dazu fünf mit 100.
        Assert.InRange(Factor(starter, "form"), 125, 128);
        Assert.True(Factor(starter, "home") > 3 && Factor(forecasts["f4"], "home") < -3);
        Assert.True(forecasts["f2"].Points.PointsIfShort < forecasts["f3"].Points.PointsIfShort);
        Assert.DoesNotContain("nicht da", forecasts.Keys);
    }

    [DatabaseFact]
    public async Task Odds_CountOnlyFromBeforeTheKickoff()
    {
        var odds = new MatchOdds
        {
            MatchId = "pf7", CompetitionId = "77", HomeWinProbability = 0.8, DrawProbability = 0.1, AwayWinProbability = 0.1,
            SourceHomeTeam = "x", SourceAwayTeam = "y", UpdatedAt = Kickoff.AddMinutes(30),
        };
        _db.MatchOdds.Add(odds);
        await _db.SaveChangesAsync();
        var late = (await ForecastAsync())["f1"];

        odds.UpdatedAt = Kickoff.AddHours(-3);
        await _db.SaveChangesAsync();
        var early = (await ForecastAsync())["f1"];

        Assert.Equal((false, true), (late.Match!.HasOdds, early.Match!.HasOdds));
        Assert.Equal(0.7 * 55, Factor(early, "opponent") + Factor(early, "home"), 3);
    }

    [DatabaseFact]
    public async Task Sources_AddTheirReasons()
    {
        _db.SetPieceTakers.AddRange(
            new SetPieceTaker { PlayerId = "f1", Kind = SetPieceKind.Penalty, IsMain = true },
            new SetPieceTaker { PlayerId = "f2", Kind = SetPieceKind.Penalty, IsMain = true },
            new SetPieceTaker { PlayerId = "f1", Kind = SetPieceKind.Corner, IsMain = true });
        _db.CupMatches.AddRange(
            new CupMatch { TeamId = "a", Competition = "DFB-Pokal", OpponentName = "x", KickoffAt = Kickoff.AddDays(-3) },
            new CupMatch { TeamId = "b", Competition = "DFB-Pokal", OpponentName = "y", KickoffAt = Kickoff.AddDays(-9) });
        // f2 fällt aus, also schießt f1 alle Elfmeter.
        Predict("f2", StartingChance.RuledOut, "LigaInsider", Now);
        // Ein Tor ohne jeden Abschluss davor und eines, das wieder aberkannt wurde.
        Live("f1", 5, 100).Events = [Event("1", 4294, 80), Event("2", 4294, 80), Event("3", 4294, -80), Event("4", 1, 5)];
        await _db.SaveChangesAsync();

        var forecasts = await ForecastAsync();

        Assert.Equal((7.3, 5.0, -2.0), (Factor(forecasts["f1"], "penalties"), Factor(forecasts["f1"], "setPieces"), Factor(forecasts["f1"], "midweek")));
        Assert.InRange(Factor(forecasts["f1"], "chances"), -3.2, -2.6); // 40 Punkte für ein Tor, verteilt auf 14 Spiele
        Assert.Equal((0, 0), (forecasts["f2"].Points.Expected, Factor(forecasts["f4"], "midweek")));

        static LiveMatchPlayerEvent Event(string id, int type, int points) => new() { EventId = id, EventTypeId = type, Points = points };
    }

    [DatabaseFact]
    public async Task OfficialLineup_CountsOnlyForItsMatch()
    {
        Predict("f1", StartingChance.Unlikely, LineupPrediction.OfficialStartingElevenSource, Now.AddDays(-1));
        await _db.SaveChangesAsync();
        Assert.Equal(0.05, (await ForecastAsync())["f1"].Points.Chance.Long);

        Predict("f1", StartingChance.Unlikely, LineupPrediction.OfficialStartingElevenSource, Kickoff.AddHours(-1));
        await _db.SaveChangesAsync();
        Assert.Equal(0, (await ForecastAsync(Kickoff.AddMinutes(-30)))["f1"].Points.Chance.Long);
    }

    /// <summary>Neue und nie gehandelte Spieler haben keine Spieltagspunkte, stehen aber in der Spielansicht.</summary>
    [DatabaseFact]
    public async Task MissingMatchdays_AreFilledFromTheLiveMatches()
    {
        for (var day = 1; day <= 5; day++)
        {
            Live("f3", day, day == 5 ? 10 : 200);
            Live("f1", day, 999); // schon gespeichert, bleibt bei 100
        }

        await _db.SaveChangesAsync();

        var forecasts = await ForecastAsync();

        Assert.InRange(Factor(forecasts["f1"], "form"), 125, 128);
        Assert.InRange(Factor(forecasts["f3"], "form"), 118, 125); // vier Spiele mit 200, dazu 89 wie neun Spiele
        Assert.Equal(0.7, forecasts["f3"].Points.Chance.Long);
    }

    /// <summary>Die Live-Hochrechnung fragt nach dem laufenden Spieltag; dessen eigene Punkte dürfen nicht in die Form.</summary>
    [DatabaseFact]
    public async Task Matchday_LeavesItsOwnPointsOut()
    {
        Played("f1", "42", 7, 900, 90);
        await _db.SaveChangesAsync();

        var forecast = (await new PointsForecastService(_db, new FixedTime(Kickoff.AddHours(1))).ForecastAsync(["f1"], default, matchdayNumber: 7))["f1"];

        Assert.Equal(7, forecast.Match!.MatchdayNumber);
        Assert.InRange(Factor(forecast, "form"), 125, 128);
    }

    private Task<IReadOnlyDictionary<string, PlayerForecast>> ForecastAsync(DateTimeOffset? now = null) =>
        new PointsForecastService(_db, new FixedTime(now ?? Now)).ForecastAsync(["f1", "f2", "f3", "f4", "nicht da"], default);

    private void Played(string playerId, string seasonId, int matchday, int points, int minutes) =>
        _db.PlayerMatchdayPerformances.Add(new PlayerMatchdayPerformance
        {
            PlayerId = playerId, SeasonId = seasonId, MatchdayNumber = matchday, Points = points, MinutesPlayed = minutes, StartedInLineup = minutes >= 60,
        });

    private LiveMatchPlayer Live(string playerId, int matchday, int points) =>
        _db.LiveMatchPlayers.Add(new LiveMatchPlayer
        {
            MatchId = $"pf{matchday}", TeamId = "a", PlayerId = playerId, PlayerName = playerId, Points = points,
        }).Entity;

    private void Predict(string playerId, StartingChance chance, string source, DateTimeOffset at) =>
        _db.LineupPredictions.Add(new LineupPrediction { PlayerId = playerId, StartProbability = chance, Source = source, ScrapedAt = at });

    private static double Factor(PlayerForecast forecast, string key) =>
        Math.Round(forecast.Points.Factors.FirstOrDefault(factor => factor.Key == key)?.Points ?? 0, 4);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
