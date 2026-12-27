using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class PointsForecastTests
{
    private static readonly PlayingChance Certain = new(1, 0);

    [Fact]
    public void OneBrilliantMatch_MovesTheForecastOnlyALittle()
    {
        var once = Forecast([new(1, 300, true)]).PointsIfLong;
        var often = Forecast([.. Enumerable.Range(1, 14).Select(day => new SeasonMatch(day, 300, true))]).PointsIfLong;

        Assert.InRange(once, 100, 115); // 89 wären es ohne das Spiel
        Assert.InRange(often, 200, 230);
    }

    /// <summary>Früher zählten zehn Minuten wie ein ganzes Spiel und drückten Spieler, die in die Startelf rücken.</summary>
    [Fact]
    public void ShortAppearances_DoNotTouchTheForecastForAStarter()
    {
        SeasonMatch[] starts = [new(1, 120, true), new(2, 140, true)];
        SeasonMatch[] withSubstitutions = [.. starts, new(3, 5, false), new(4, 0, false)];

        Assert.Equal(Forecast(starts).PointsIfLong, Forecast(withSubstitutions).PointsIfLong, 6);
        Assert.True(Forecast(withSubstitutions).PointsIfShort < Forecast(starts).PointsIfShort);
    }

    [Fact]
    public void RecentMatches_CountABitMore()
    {
        var rising = Forecast([.. Enumerable.Range(1, 10).Select(day => new SeasonMatch(day, day * 20, true))]);
        var falling = Forecast([.. Enumerable.Range(1, 10).Select(day => new SeasonMatch(day, 220 - day * 20, true))]);

        Assert.InRange(rising.PointsIfLong - falling.PointsIfLong, 1, 10);
    }

    [Fact]
    public void PreviousSeason_CountsMostBeforeTheFirstMatchday()
    {
        var strong = new PointsForecastInput { Position = 3, MatchdayNumber = 1, PreviousSeasonMatches = 30, PreviousSeasonPoints = 30 * 160, Chance = Certain };
        var played = strong with { MatchdayNumber = 11, Season = [.. Enumerable.Range(1, 10).Select(day => new SeasonMatch(day, 80, true))] };

        Assert.InRange(PointsForecastCalculator.Forecast(strong).PointsIfLong, 145, 155);
        Assert.InRange(PointsForecastCalculator.Forecast(played).PointsIfLong, 105, 125);
        Assert.InRange(Forecast([]).PointsIfLong, 85, 92); // niemand kennt ihn: etwas unter dem Schnitt
    }

    [Fact]
    public void Match_SplitsIntoOpponentAndVenue()
    {
        var input = new PointsForecastInput { Position = 4, Chance = Certain };
        var favourite = PointsForecastCalculator.Forecast(input with { Match = new MatchOutlook(0.6, 0.1) });
        var outsider = PointsForecastCalculator.Forecast(input with { Match = new MatchOutlook(-0.6, -0.1) });

        Assert.Equal([("Form", 89.0), ("Gegner", 27.5), ("Heimspiel", 5.5)], Shown(favourite));
        Assert.Equal([("Form", 89.0), ("Gegner", -27.5), ("Auswärtsspiel", -5.5)], Shown(outsider));
    }

    [Fact]
    public void Penalties_CountByShareInsteadOfByLuck()
    {
        SeasonMatch[] season = [.. Enumerable.Range(1, 9).Select(day => new SeasonMatch(day, 100, true, PenaltyPoints: day <= 2 ? 80 : 0))];
        var taker = Input(season) with { PenaltyShare = 1 };

        Assert.Equal(7.3, Factor(PointsForecastCalculator.Forecast(taker with { Season = [] }), "penalties"), 6);
        Assert.InRange(Factor(PointsForecastCalculator.Forecast(taker), "penalties"), -2, 0);
        Assert.InRange(Factor(Forecast(season), "penalties"), -8, -5); // schießt künftig keine mehr
    }

    [Fact]
    public void SetPiecesChancesAndMidweek_AddTheirPart()
    {
        var input = Input([new(1, 100, true, LuckyGoals: 1)]) with
        {
            Corners = SetPieceRole.Main, FreeKicks = SetPieceRole.Main, PlayedMidweek = true,
        };
        var forecast = PointsForecastCalculator.Forecast(input);

        Assert.Equal((-2.8, 8.0, -2.0), (Math.Round(Factor(forecast, "chances"), 1), Factor(forecast, "setPieces"), Factor(forecast, "midweek")));
        Assert.Equal(1.5, Factor(PointsForecastCalculator.Forecast(input with { Corners = SetPieceRole.Candidate, FreeKicks = SetPieceRole.Candidate }), "setPieces"));
        Assert.Equal(forecast.PointsIfLong, forecast.Factors.Sum(factor => factor.Points), 6);
    }

    [Fact]
    public void Expected_CombinesLongAndShortAppearances()
    {
        var forecast = PointsForecastCalculator.Forecast(Input([]) with { Chance = new PlayingChance(0.4, 0.35) });

        Assert.Equal(0.4 * forecast.PointsIfLong + 0.35 * 30, forecast.Expected, 6);
        Assert.Equal(0.35 * 30, forecast.ShortContribution, 6);
        Assert.Equal(0, PointsForecastCalculator.Forecast(Input([]) with { Chance = default }).Expected);
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 90)]
    [InlineData(4, 130)]
    public void Range_IsWidestForStrikers(int position, int smallestWidth)
    {
        var forecast = PointsForecastCalculator.Forecast(new PointsForecastInput { Position = position, Chance = Certain });

        Assert.InRange(forecast.High - forecast.Low, smallestWidth, smallestWidth + 25);
        Assert.InRange(forecast.PointsIfLong, forecast.Low, forecast.High);
    }

    private static PointsForecast Forecast(IReadOnlyList<SeasonMatch> season) => PointsForecastCalculator.Forecast(Input(season));

    private static PointsForecastInput Input(IReadOnlyList<SeasonMatch> season) =>
        new() { Position = 3, MatchdayNumber = 15, Season = season, Chance = Certain };

    private static double Factor(PointsForecast forecast, string key) => forecast.Factors.FirstOrDefault(factor => factor.Key == key)?.Points ?? 0;

    private static IEnumerable<(string, double)> Shown(PointsForecast forecast) =>
        forecast.Factors.Select(factor => (factor.Label, Math.Round(factor.Points, 1)));
}
