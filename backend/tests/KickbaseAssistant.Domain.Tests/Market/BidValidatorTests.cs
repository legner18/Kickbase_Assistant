using KickbaseAssistant.Domain.Market;

namespace KickbaseAssistant.Domain.Tests.Market;

public class BidValidatorTests
{
    // Teamwert 100 Mio., Kontostand 0 → Grenze −33 Mio.
    private const double TeamValue = 100_000_000;

    [Fact]
    public void Check_WithinFloor_IsValid()
    {
        var check = BidValidator.Check(20_000_000, listed: true, isMine: false, balance: 0, TeamValue, otherOpenOffersTotal: 10_000_000);

        Assert.True(check.IsValid);
        Assert.Equal(-30_000_000, check.BalanceAfter);
        Assert.Equal(-33_000_000, check.Floor, precision: 0);
    }

    [Fact]
    public void Check_JustAboveFloor_IsValid()
    {
        var check = BidValidator.Check(32_990_000, listed: true, isMine: false, balance: 0, TeamValue, otherOpenOffersTotal: 0);

        Assert.True(check.IsValid);
    }

    [Fact]
    public void Check_BelowFloorAfterOpenOffers_IsRejected()
    {
        var check = BidValidator.Check(20_000_000, listed: true, isMine: false, balance: 0, TeamValue, otherOpenOffersTotal: 14_000_000);

        Assert.Equal(BidProblem.BelowFloor, check.Problem);
        Assert.Contains("33-%-Grenze", check.Message);
        Assert.Contains("-34.000.000 €", check.Message);
    }

    [Fact]
    public void Check_NegativeBalance_ShrinksFloor()
    {
        // Kontostand −10 Mio.: Grenze = −0,33 × (100 − 10) Mio. = −29,7 Mio.
        var check = BidValidator.Check(20_000_000, listed: true, isMine: false, balance: -10_000_000, TeamValue, otherOpenOffersTotal: 0);

        Assert.Equal(BidProblem.BelowFloor, check.Problem);
        Assert.Equal(-29_700_000, check.Floor, precision: 0);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Check_NonPositivePrice_IsRejected(int price)
    {
        Assert.Equal(BidProblem.InvalidPrice, BidValidator.Check(price, true, false, 0, TeamValue, 0).Problem);
    }

    [Fact]
    public void Check_NotListed_IsRejected()
    {
        Assert.Equal(BidProblem.NotListed, BidValidator.Check(1_000_000, false, false, 0, TeamValue, 0).Problem);
    }

    [Fact]
    public void Check_OwnPlayer_IsRejected()
    {
        Assert.Equal(BidProblem.OwnPlayer, BidValidator.Check(1_000_000, true, true, 0, TeamValue, 0).Problem);
    }
}
