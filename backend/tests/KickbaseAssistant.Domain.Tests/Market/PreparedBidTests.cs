using KickbaseAssistant.Domain.Market;

namespace KickbaseAssistant.Domain.Tests.Market;

public class PreparedBidTests
{
    private static PreparedBid NewBid() => new() { UserId = "u1", LeagueId = "t1", PlayerId = "p5", Price = 6_000_000 };

    [Fact]
    public void NewBid_IsPrepared()
    {
        Assert.Equal(PreparedBidStatus.Prepared, NewBid().Status);
    }

    [Fact]
    public void MarkSent_SetsSentAtAndClearsError()
    {
        var bid = NewBid();
        bid.MarkFailed("Kickbase hat abgelehnt");
        var now = new DateTimeOffset(2026, 12, 17, 20, 0, 0, TimeSpan.Zero);

        bid.MarkSent(now);

        Assert.Equal(PreparedBidStatus.Sent, bid.Status);
        Assert.Equal(now, bid.SentAt);
        Assert.Null(bid.Error);
    }

    [Fact]
    public void MarkFailed_KeepsTruncatedError()
    {
        var bid = NewBid();

        bid.MarkFailed(new string('x', 800));

        Assert.Equal(PreparedBidStatus.Failed, bid.Status);
        Assert.Equal(PreparedBid.MaxErrorLength, bid.Error!.Length);
    }

    [Fact]
    public void ChangePrice_AfterSent_ReopensBid()
    {
        var bid = NewBid();
        bid.MarkSent(DateTimeOffset.UtcNow);

        bid.ChangePrice(7_000_000);

        Assert.Equal(PreparedBidStatus.Prepared, bid.Status);
        Assert.Equal(7_000_000, bid.Price);
        Assert.Null(bid.SentAt);
    }
}
