using System.Text.Json;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Market;

namespace KickbaseAssistant.Infrastructure.Tests.Market;

public class MarketDtoTests
{
    // Form wie GET /v4/leagues/{l}/market: p5 von Kickbase mit meinem Gebot, p2 von mir angeboten
    // mit einem Gebot von Anna.
    private const string MarketJson = """
        {
          "it": [
            { "i": "p5", "n": "Flügel", "tid": "2", "pos": 3, "mv": 6400000, "prc": 6400000, "p": 640, "ap": 53,
              "ofc": 2, "exs": 3600, "uop": 6900000, "uoid": "o-77" },
            { "i": "p2", "n": "Abwehr", "tid": "3", "pos": 2, "mv": 8900000, "prc": 9500000, "p": 1210, "ap": 101,
              "ofc": 1, "exs": 7200, "u": { "i": "u1", "n": "Owner Test" },
              "ofs": [ { "u": "m2", "unm": "Anna", "uoid": "o-1", "uop": 9100000 } ] }
          ]
        }
        """;

    private static List<KickbaseMarketPlayerDto> Parse(string json) =>
        JsonSerializer.Deserialize<KickbaseMarketResponseDto>(json)!.Players;

    [Fact]
    public void Deserialize_ReadsOwnOfferSellerAndIncomingOffers()
    {
        var players = Parse(MarketJson);

        var kickbaseListing = players.Single(p => p.Id == "p5");
        Assert.Null(kickbaseListing.Seller);
        Assert.Equal("o-77", kickbaseListing.UserOfferId);
        Assert.Equal(6_900_000, kickbaseListing.UserOfferPrice);

        var ownListing = players.Single(p => p.Id == "p2");
        Assert.Equal("u1", ownListing.Seller!.Id);
        Assert.Equal("Owner Test", ownListing.Seller.Name);
        var offer = Assert.Single(ownListing.Offers!);
        Assert.Equal(("m2", "Anna", "o-1", 9_100_000), (offer.UserId, offer.UserName, offer.OfferId, offer.Price));
    }

    [Fact]
    public void Deserialize_UnexpectedShapes_DoNotBreakTheList()
    {
        // Numerische Ids, Verkäufer als bloße Id, ofs als Objekt - alles nicht verifiziert.
        const string json = """
            { "it": [ { "i": "p6", "n": "Knipser", "tid": "3", "uoid": 123, "u": 42, "ofs": { "x": 1 } },
                      { "i": "p7", "n": "Neu", "tid": "4", "ofs": [ { "uoid": "o-2", "uop": "kaputt" }, { "uoid": 5, "uop": 100 } ] } ] }
            """;

        var players = Parse(json);

        Assert.Equal("123", players[0].UserOfferId);
        Assert.Equal("42", players[0].Seller!.Id);
        Assert.Null(players[0].Offers);
        var offer = Assert.Single(players[1].Offers!);
        Assert.Equal("5", offer.OfferId);
    }

    [Fact]
    public void ManagerListing_HasNoExpiry_KickbaseListingAlwaysHasOne()
    {
        const string json = """
            { "it": [ { "i": "p1", "n": "Von Anna", "tid": "3", "u": { "i": "m2", "n": "Anna" } },
                      { "i": "p2", "n": "Ohne Namen", "tid": "3", "u": { "i": "m3" } },
                      { "i": "p3", "n": "Kickbase", "tid": "3", "exs": 90 },
                      { "i": "p4", "n": "Gleich vorbei", "tid": "3", "exs": 0, "u": { "i": "0" } } ] }
            """;
        var now = DateTimeOffset.UtcNow;

        var players = Parse(json);

        Assert.Equal((null, "m2", "Anna"), (players[0].EndsAt(now), players[0].SellerId, players[0].SellerName));
        Assert.Equal((null, "m3", "Manager"), (players[1].EndsAt(now), players[1].SellerId, players[1].SellerName));
        Assert.Equal((now.AddSeconds(90), null, null), (players[2].EndsAt(now), players[2].SellerId, players[2].SellerName));
        Assert.Equal((now, null, null), (players[3].EndsAt(now), players[3].SellerId, players[3].SellerName));
    }

    [Fact]
    public void IncomingOffer_WithoutManager_IsFromKickbase()
    {
        const string json = """
            { "it": [ { "i": "p1", "n": "Mein Spieler", "tid": "3", "u": { "i": "u1", "n": "Ich" },
                        "ofs": [ { "uoid": "o-1", "uop": 100 }, { "u": "m2", "uoid": "o-2", "uop": 200 } ] } ] }
            """;

        var listing = MarketListing.From(Parse(json)[0], DateTimeOffset.UtcNow);

        Assert.Equal(["Kickbase", "Unbekannt"], listing.Offers.Select(offer => offer.ManagerName));
    }

    [Fact]
    public void Snapshot_CountsOnlyMyOffersOnOtherPlayers_AndReplacesOwnBidWhenChanging()
    {
        var now = DateTimeOffset.UtcNow;
        var listings = Parse(MarketJson).Select(p => MarketListing.From(p, now)).ToList();
        var snapshot = new MarketSnapshot("t1", "u1", listings, balance: 1_000_000, teamValue: 30_000_000, ownPlayerIds: new HashSet<string> { "p1", "p2" });

        Assert.Equal(6_900_000, snapshot.Budget.OpenOffersTotal);
        Assert.Equal(-5_900_000, snapshot.Budget.BalanceAfterOffers);
        Assert.Equal(-9_900_000, snapshot.Budget.Floor, precision: 0);
        Assert.True(snapshot.IsMine("p2"));

        // Gebot auf p5 ändern: das alte (6,9 Mio.) wird ersetzt, 10,8 Mio. lassen 1 − 10,8 = −9,8 Mio.
        Assert.True(snapshot.CheckBid("p5", 10_800_000).IsValid);
        Assert.False(snapshot.CheckBid("p5", 11_000_000).IsValid);
        Assert.False(snapshot.CheckBid("p2", 1_000_000).IsValid);
    }

    [Fact]
    public void LineupOverview_IsParsed()
    {
        using var doc = JsonDocument.Parse("""
            { "t": "4-4-2", "lis": "2026-12-19T14:30:00Z",
              "lp": [ { "pi": "p1", "pos": 1, "lo": 1, "mdln": 15 }, { "pi": "p2", "pos": 2, "lo": 2 } ] }
            """);

        var lineup = KickbaseLineupDto.Parse(doc.RootElement);

        Assert.Equal("4-4-2", lineup.Formation);
        Assert.Equal(new DateTimeOffset(2026, 12, 19, 14, 30, 0, TimeSpan.Zero), lineup.LockedAt);
        Assert.Equal(15, lineup.Matchday);
        Assert.Equal(["p1", "p2"], lineup.Players.Select(p => p.PlayerId));
        Assert.True(lineup.IsComplete);
    }
}
