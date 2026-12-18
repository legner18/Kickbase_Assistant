using KickbaseAssistant.Domain.Monitoring;

namespace KickbaseAssistant.Domain.Tests.Monitoring;

public class DataFreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 7, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ByAge()
    {
        Assert.Equal(DataState.Missing, DataFreshness.ByAge(null, DataFreshness.Balance, Now));
        Assert.Equal(DataState.Ok, DataFreshness.ByAge(Now.AddHours(-2), DataFreshness.Balance, Now));
        Assert.Equal(DataState.Stale, DataFreshness.ByAge(Now.AddHours(-3), DataFreshness.Balance, Now));
    }

    [Fact]
    public void MarketScan_IsNotOutdatedAfterTheNight()
    {
        // Letzter Lauf um 22:30 Uhr, der nächste um 8 Uhr.
        Assert.Equal(DataState.Ok, DataFreshness.ByAge(Now.AddHours(-9.5), DataFreshness.MarketScan, Now));
    }

    [Theory]
    // Deutsche Zeit im Winter: UTC + 1. Ab 23 Uhr müssen die Werte von heute da sein.
    [InlineData("2026-12-18T21:59:00Z", "2026-12-17")]
    [InlineData("2026-12-18T22:00:00Z", "2026-12-18")]
    [InlineData("2026-12-18T23:30:00Z", "2026-12-18")]
    [InlineData("2026-12-19T06:00:00Z", "2026-12-18")]
    // Sommerzeit: UTC + 2.
    [InlineData("2026-07-01T21:00:00Z", "2026-07-01")]
    public void ExpectedMarketValueDate(string now, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), DataFreshness.ExpectedMarketValueDate(DateTimeOffset.Parse(now)));
}
