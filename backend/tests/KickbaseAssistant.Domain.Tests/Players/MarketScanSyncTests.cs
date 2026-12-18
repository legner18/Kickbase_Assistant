using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class MarketScanSyncTests
{
    private static readonly DateTimeOffset Expiry = new(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);

    private static MarketScanRowState Row(string playerId, int price = 1_000_000, int offers = 0, DateTimeOffset? expiresAt = null) =>
        new(playerId, price, offers, expiresAt ?? Expiry);

    private static MarketListingSnapshot Listing(string playerId, int price = 1_000_000, int offers = 0, DateTimeOffset? expiresAt = null) =>
        new(playerId, $"Spieler {playerId}", price, offers, expiresAt ?? Expiry);

    [Fact]
    public void Unchanged_market_needs_nothing()
    {
        var update = MarketScanSync.Plan([Row("1"), Row("2")], [Listing("1"), Listing("2")], maxNew: 10);

        Assert.True(update.IsEmpty);
    }

    [Fact]
    public void New_gone_and_changed_players_are_told_apart()
    {
        var update = MarketScanSync.Plan(
            [Row("1"), Row("2"), Row("3", price: 2_000_000)],
            [Listing("1"), Listing("3", price: 2_500_000), Listing("4")],
            maxNew: 10);

        Assert.Equal(["4"], update.NewListings.Select(listing => listing.PlayerId));
        Assert.Equal(0, update.DeferredCount);
        Assert.Equal(["2"], update.GonePlayerIds);
        var changed = Assert.Single(update.ChangedListings);
        Assert.Equal("3", changed.PlayerId);
        Assert.Equal(2_500_000, changed.Price);
        Assert.False(update.IsEmpty);
    }

    [Fact]
    public void New_offer_counts_are_a_change()
    {
        var update = MarketScanSync.Plan([Row("1", offers: 0)], [Listing("1", offers: 2)], maxNew: 10);

        Assert.Equal(["1"], update.ChangedListings.Select(listing => listing.PlayerId));
    }

    [Fact]
    public void Expiry_jitter_of_a_few_seconds_is_no_change()
    {
        var update = MarketScanSync.Plan([Row("1")], [Listing("1", expiresAt: Expiry.AddSeconds(-20))], maxNew: 10);

        Assert.True(update.IsEmpty);
    }

    [Fact]
    public void Expiry_moved_by_a_minute_or_more_is_a_change()
    {
        var update = MarketScanSync.Plan([Row("1")], [Listing("1", expiresAt: Expiry.AddHours(1))], maxNew: 10);

        Assert.Single(update.ChangedListings);
    }

    [Fact]
    public void Listing_of_a_manager_without_expiry_stays_unchanged()
    {
        var row = new MarketScanRowState("1", 1_000_000, 0, ExpiresAt: null, SellerId: "m2");
        var listing = new MarketListingSnapshot("1", "Spieler 1", 1_000_000, 0, ExpiresAt: null, SellerId: "m2", SellerName: "Anna");

        Assert.True(MarketScanSync.Plan([row], [listing], maxNew: 10).IsEmpty);
    }

    [Fact]
    public void New_seller_is_a_change_even_at_the_same_price()
    {
        var listing = Listing("1") with { SellerId = "m2" };

        Assert.True(MarketScanSync.HasChanged(Row("1"), listing));
        Assert.True(MarketScanSync.HasChanged(Row("1") with { SellerId = "m3" }, listing));
    }

    [Fact]
    public void Expiry_that_appears_or_disappears_is_a_change()
    {
        Assert.True(MarketScanSync.HasChanged(Row("1"), Listing("1") with { ExpiresAt = null }));
        Assert.True(MarketScanSync.HasChanged(Row("1") with { ExpiresAt = null }, Listing("1")));
    }

    [Fact]
    public void Only_the_allowed_number_of_new_players_is_scored_in_market_order()
    {
        var listings = Enumerable.Range(1, 14).Select(number => Listing(number.ToString())).ToList();

        var update = MarketScanSync.Plan([], listings, maxNew: 10);

        Assert.Equal(Enumerable.Range(1, 10).Select(number => number.ToString()), update.NewListings.Select(listing => listing.PlayerId));
        Assert.Equal(4, update.DeferredCount);
        Assert.False(update.IsEmpty);
    }

    [Fact]
    public void Deferred_players_follow_in_the_next_run()
    {
        var listings = Enumerable.Range(1, 14).Select(number => Listing(number.ToString())).ToList();
        var firstRun = MarketScanSync.Plan([], listings, maxNew: 10);

        var secondRun = MarketScanSync.Plan(
            firstRun.NewListings.Select(listing => Row(listing.PlayerId)).ToList(), listings, maxNew: 10);

        Assert.Equal(["11", "12", "13", "14"], secondRun.NewListings.Select(listing => listing.PlayerId));
        Assert.Equal(0, secondRun.DeferredCount);
        Assert.Empty(secondRun.GonePlayerIds);
    }

    [Fact]
    public void Duplicates_count_once()
    {
        var update = MarketScanSync.Plan(
            [Row("1"), Row("1"), Row("2"), Row("2")],
            [Listing("1", price: 1_500_000), Listing("1", price: 1_500_000), Listing("3"), Listing("3")],
            maxNew: 10);

        Assert.Equal(["3"], update.NewListings.Select(listing => listing.PlayerId));
        Assert.Equal(["2"], update.GonePlayerIds);
        Assert.Equal(["1"], update.ChangedListings.Select(listing => listing.PlayerId));
    }

    [Fact]
    public void Empty_market_removes_every_row()
    {
        var update = MarketScanSync.Plan([Row("1"), Row("2")], [], maxNew: 10);

        Assert.Equal(["1", "2"], update.GonePlayerIds);
    }

    [Fact]
    public void Zero_allowed_defers_all_new_players()
    {
        var update = MarketScanSync.Plan([], [Listing("1"), Listing("2")], maxNew: 0);

        Assert.Empty(update.NewListings);
        Assert.Equal(2, update.DeferredCount);
    }
}
