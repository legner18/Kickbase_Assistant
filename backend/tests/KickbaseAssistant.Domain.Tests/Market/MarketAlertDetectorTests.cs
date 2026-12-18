using KickbaseAssistant.Domain.Market;

namespace KickbaseAssistant.Domain.Tests.Market;

public class MarketAlertDetectorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);

    private static OwnBid Bid(string playerId = "p1", DateTimeOffset? expiresAt = null) =>
        new(playerId, "Leo Mitte", 9_100_000, 8_900_000, expiresAt ?? Now.AddMinutes(-1), Now.AddHours(-3));

    private static PendingTransferResult Pending(OwnBid? bid = null, DateTimeOffset? endedAt = null) =>
        new(bid ?? Bid(), endedAt ?? Now);

    private static TransferActivity Transfer(string? buyer, string? seller = null, string playerId = "p1", DateTimeOffset? at = null) =>
        new(playerId, "Leo Mitte", at ?? Now.AddMinutes(-1), 9_300_000, buyer, seller);

    private static ReceivedOffer Offer(string key) => new(key, "p1", "Leo Mitte", "Anna", 9_100_000, 8_900_000);

    [Fact]
    public void NewOffers_OnlyThoseNotSeenBefore()
    {
        var result = MarketAlertDetector.NewOffers(new HashSet<string> { "a" }, [Offer("a"), Offer("b")]);

        Assert.Equal(["b"], result.Select(offer => offer.OfferKey));
    }

    [Fact]
    public void NewOffers_SameOffersAgain_Nothing()
    {
        Assert.Empty(MarketAlertDetector.NewOffers(new HashSet<string> { "a", "b" }, [Offer("a"), Offer("b")]));
    }

    [Fact]
    public void EndedBids_ListingGone_IsEnded()
    {
        var ended = MarketAlertDetector.EndedBids([Bid()], new HashSet<string>(), new HashSet<string>(), Now);

        Assert.Single(ended);
    }

    [Fact]
    public void EndedBids_BidWithdrawnWhileStillListed_NoResult()
    {
        var ended = MarketAlertDetector.EndedBids([Bid()], new HashSet<string>(), new HashSet<string> { "p1" }, Now);

        Assert.Empty(ended);
    }

    [Fact]
    public void EndedBids_BidStillThere_NoResult()
    {
        var ended = MarketAlertDetector.EndedBids([Bid()], new HashSet<string> { "p1" }, new HashSet<string> { "p1" }, Now);

        Assert.Empty(ended);
    }

    [Fact]
    public void EndedBids_LongExpired_NoLatePush()
    {
        var ended = MarketAlertDetector.EndedBids([Bid(expiresAt: Now.AddDays(-2))], new HashSet<string>(), new HashSet<string>(), Now);

        Assert.Empty(ended);
    }

    [Fact]
    public void EndedBids_OnManagerListingWithoutExpiry_IsEnded()
    {
        var ended = MarketAlertDetector.EndedBids([Bid() with { ExpiresAt = null }], new HashSet<string>(), new HashSet<string>(), Now);

        Assert.Single(ended);
    }

    [Fact]
    public void DecideTransferResult_IBoughtHim_Won()
    {
        var decision = MarketAlertDetector.DecideTransferResult(Pending(), "Lukas", [Transfer(" lukas ")], isInMySquad: false, Now);

        Assert.Equal(TransferOutcome.Won, decision?.Outcome);
        Assert.NotNull(decision?.Transfer);
    }

    [Fact]
    public void DecideTransferResult_SomeoneElseBoughtHim_Lost()
    {
        var decision = MarketAlertDetector.DecideTransferResult(Pending(), "Lukas", [Transfer("Anna", "Ben")], isInMySquad: false, Now);

        Assert.Equal(TransferOutcome.Lost, decision?.Outcome);
        Assert.Equal("Anna", decision?.Transfer?.BuyerName);
    }

    [Fact]
    public void DecideTransferResult_OlderTransferOfSamePlayer_IsIgnored()
    {
        // Der Verkäufer hat ihn vor Tagen gekauft - das ist nicht der Ausgang meines Gebots.
        var old = Transfer("Ben", at: Now.AddDays(-3));

        var decision = MarketAlertDetector.DecideTransferResult(Pending(), "Lukas", [old], isInMySquad: false, Now);

        Assert.Null(decision);
    }

    [Fact]
    public void DecideTransferResult_NoTransferButInSquad_Won()
    {
        var decision = MarketAlertDetector.DecideTransferResult(Pending(), "Lukas", [], isInMySquad: true, Now);

        Assert.Equal(TransferOutcome.Won, decision?.Outcome);
        Assert.Null(decision?.Transfer);
    }

    [Fact]
    public void DecideTransferResult_NothingKnownYet_Waits()
    {
        var decision = MarketAlertDetector.DecideTransferResult(Pending(endedAt: Now.AddMinutes(-5)), "Lukas", [], isInMySquad: false, Now);

        Assert.Null(decision);
    }

    [Fact]
    public void DecideTransferResult_NothingKnownAfterWaitTime_Lost()
    {
        var endedAt = Now - MarketAlertDetector.ResultWaitTime;

        var decision = MarketAlertDetector.DecideTransferResult(Pending(endedAt: endedAt), "Lukas", [], isInMySquad: false, Now);

        Assert.Equal(TransferOutcome.Lost, decision?.Outcome);
    }

    [Fact]
    public void TransfersOfOthers_SkipsMyBuysAndSells()
    {
        var transfers = new[]
        {
            Transfer("Lukas", playerId: "a"),
            Transfer(null, "Lukas", playerId: "b"),
            Transfer("Anna", "Lukas", playerId: "c"),
            Transfer("Anna", playerId: "d"),
            Transfer("Anna", "Ben", playerId: "e"),
        };

        var others = MarketAlertDetector.TransfersOfOthers(transfers, "Lukas");

        Assert.Equal(["d", "e"], others.Select(t => t.PlayerId));
    }
}
