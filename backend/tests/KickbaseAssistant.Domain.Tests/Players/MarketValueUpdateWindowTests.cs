using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class MarketValueUpdateWindowTests
{
    [Theory]
    [InlineData("2026-12-21T21:59:59+01:00", MarketValueUpdatePhase.None)]
    [InlineData("2026-12-21T22:00:00+01:00", MarketValueUpdatePhase.Running)]
    [InlineData("2026-12-21T22:44:59+01:00", MarketValueUpdatePhase.Running)]
    [InlineData("2026-12-21T22:45:00+01:00", MarketValueUpdatePhase.Done)]
    [InlineData("2026-12-21T23:00:00+01:00", MarketValueUpdatePhase.None)] // um 23:05 folgt der Lauf über alle Spieler
    [InlineData("2026-12-21T21:10:00+00:00", MarketValueUpdatePhase.Running)] // Winterzeit
    [InlineData("2026-07-01T20:10:00+00:00", MarketValueUpdatePhase.Running)] // Sommerzeit
    [InlineData("2026-07-01T21:10:00+00:00", MarketValueUpdatePhase.None)]
    public void PhaseAt_FollowsTheUpdateInGermanTime(string time, MarketValueUpdatePhase expected) =>
        Assert.Equal(expected, MarketValueUpdateWindow.PhaseAt(DateTimeOffset.Parse(time), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")));
}
