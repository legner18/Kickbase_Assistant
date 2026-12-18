using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class MarketValuePredictorTests
{
    [Theory]
    [InlineData("2026-12-19T15:00:00+01:00", "2026-12-18T22:00:00+01:00")]
    [InlineData("2026-12-19T22:00:00+01:00", "2026-12-18T22:00:00+01:00")] // genau zum Update: noch davor
    [InlineData("2026-12-19T22:00:01+01:00", "2026-12-19T22:00:00+01:00")]
    [InlineData("2026-12-19T23:30:00+00:00", "2026-12-19T22:00:00+01:00")] // in Deutschland schon der 20.
    [InlineData("2026-03-29T12:00:00+02:00", "2026-03-28T22:00:00+01:00")] // Sommerzeit beginnt dazwischen
    [InlineData("2026-10-25T12:00:00+01:00", "2026-10-24T22:00:00+02:00")]
    public void LastUpdateBefore_IsTenPmInGermany(string time, string expected)
    {
        var update = MarketValuePredictor.LastUpdateBefore(
            DateTimeOffset.Parse(time), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));

        Assert.Equal(DateTimeOffset.Parse(expected), update);
    }

    [Fact]
    public void PredictNextChangePercent_NoHistory_ReturnsZero()
    {
        Assert.Equal(0, MarketValuePredictor.PredictNextChangePercent([]));
    }

    [Fact]
    public void PredictNextChangePercent_ConstantTrend_ReturnsSameValue()
    {
        Assert.Equal(2.0, MarketValuePredictor.PredictNextChangePercent([2.0, 2.0, 2.0]), precision: 6);
    }

    [Fact]
    public void PredictNextChangePercent_WeightsRecentDaysMoreHeavily()
    {
        // Älteste zuerst: [0%, 0%, 6%] - der jüngste, höher gewichtete Tag zieht die Prognose
        // deutlich näher an 6% als ein ungewichteter Durchschnitt (2%) es täte.
        var result = MarketValuePredictor.PredictNextChangePercent([0.0, 0.0, 6.0]);

        Assert.True(result > 2.0);
    }

    [Fact]
    public void PredictNextValue_AppliesPercentToCurrentValue()
    {
        var predicted = MarketValuePredictor.PredictNextValue(1_000_000, 5.0);

        Assert.Equal(1_050_000, predicted, precision: 2);
    }

    [Fact]
    public void PredictNextValue_NegativeChange_DecreasesValue()
    {
        var predicted = MarketValuePredictor.PredictNextValue(1_000_000, -10.0);

        Assert.Equal(900_000, predicted, precision: 2);
    }
}
