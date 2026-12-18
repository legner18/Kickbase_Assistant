using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class MarketValueChangeCalculatorTests
{
    private static List<MarketValueHistoryPoint> Daily(long firstDay, params double[] values) =>
        values.Select((value, i) => new MarketValueHistoryPoint(firstDay + i, value)).ToList();

    [Fact]
    public void Day_change_compares_last_value_with_the_day_before()
    {
        var result = MarketValueChangeCalculator.Compute(Daily(100, 1_000_000, 1_100_000));

        Assert.NotNull(result.Day);
        Assert.Equal(100_000, result.Day!.Value.Abs);
        Assert.Equal(10, result.Day.Value.Percent, 6);
    }

    [Fact]
    public void Two_weeks_uses_calendar_days_not_number_of_points()
    {
        // 30 Tage täglich: 14-Tage-Änderung ist Wert[29] - Wert[15].
        var values = Enumerable.Range(0, 30).Select(i => 1_000_000.0 + i * 10_000).ToArray();
        var result = MarketValueChangeCalculator.Compute(Daily(500, values));

        Assert.Equal(140_000, result.TwoWeeks!.Value.Abs);
    }

    [Fact]
    public void Sparse_history_does_not_stretch_the_window()
    {
        // Nur zwei Punkte im Abstand von 60 Tagen: weder „seit gestern“ noch „14 Tage“.
        var result = MarketValueChangeCalculator.Compute(
            [new MarketValueHistoryPoint(100, 2_000_000), new MarketValueHistoryPoint(160, 6_000_000)]);

        Assert.Null(result.Day);
        Assert.Null(result.TwoWeeks);
        Assert.Equal(50, result.MomentumScore);
    }

    [Fact]
    public void Gap_inside_the_window_uses_the_last_value_before_the_window()
    {
        var history = new List<MarketValueHistoryPoint>
        {
            new(80, 1_000_000), new(84, 1_200_000), new(99, 1_500_000), new(100, 1_600_000),
        };

        var result = MarketValueChangeCalculator.Compute(history);

        Assert.Equal(400_000, result.TwoWeeks!.Value.Abs); // ab Tag 84 (≤ 100 − 14)
        Assert.Equal(100_000, result.Day!.Value.Abs);
    }

    [Fact]
    public void New_player_with_short_history_gets_no_two_week_change()
    {
        var result = MarketValueChangeCalculator.Compute(Daily(200, 500_000, 600_000, 700_000));

        Assert.Null(result.TwoWeeks);
        Assert.Equal(50, result.MomentumScore);
        Assert.NotNull(result.Day);
    }

    [Fact]
    public void Momentum_score_maps_plus_ten_percent_to_100()
    {
        var values = Enumerable.Repeat(1_000_000.0, 14).Append(1_100_000).ToArray();
        var result = MarketValueChangeCalculator.Compute(Daily(0, values));

        Assert.Equal(100, result.MomentumScore, 6);
    }

    [Fact]
    public void Too_little_history_gives_neutral_score()
    {
        var result = MarketValueChangeCalculator.Compute([new MarketValueHistoryPoint(1, 1_000_000)]);

        Assert.Null(result.Day);
        Assert.Null(result.TwoWeeks);
        Assert.Equal(50, result.MomentumScore);
    }
}
