using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class ForecastQualityTests
{
    private static ForecastResult Result(double expected, int points, bool playedLong = true, double chance = 0.9, double? average = null) =>
        new(15, expected, (int)expected - 50, (int)expected + 50, chance, points, playedLong, average);

    [Fact]
    public void Points_count_only_for_long_appearances()
    {
        var quality = ForecastQuality.From([Result(100, 130), Result(100, 40), Result(100, 5, playedLong: false)]);

        Assert.Equal(2, quality.Players);
        Assert.Equal((45, -15, 0.5), (quality.MeanError, quality.Bias, quality.InRange));
    }

    /// <summary>Beide Wege werden an denselben Spielern gemessen, sonst wäre der Vergleich schief.</summary>
    [Fact]
    public void Comparison_uses_only_players_with_an_average()
    {
        var quality = ForecastQuality.From([Result(100, 110, average: 80), Result(100, 300)]);

        Assert.Equal((1, 10, 30), (quality.ComparedPlayers, quality.ComparedError, quality.SimpleError));
    }

    [Fact]
    public void Chances_are_compared_in_steps()
    {
        var quality = ForecastQuality.From(
        [
            Result(100, 100, chance: 1), Result(100, 100, chance: 0.8), Result(100, 0, playedLong: false, chance: 0.9),
            Result(100, 0, playedLong: false, chance: 0),
        ]);

        Assert.Equal([(0, 0.2, 1), (0.8, 1, 3)], quality.Chances.Select(step => (step.From, step.To, step.Players)));
        Assert.Equal((0.9, 2 / 3.0), (Math.Round(quality.Chances[1].Predicted, 4), quality.Chances[1].Actual));
    }

    [Fact]
    public void Nothing_to_compare_gives_no_numbers()
    {
        var quality = ForecastQuality.From([]);

        Assert.Equal((0, null, null, null), (quality.Players, quality.MeanError, quality.SimpleError, quality.InRange));
        Assert.Empty(quality.Chances);
    }
}
