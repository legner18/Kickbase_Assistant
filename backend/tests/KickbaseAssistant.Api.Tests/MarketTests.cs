using System.Security.Claims;
using System.Text.Json;
using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Market;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Api.Tests;

/// <summary>
/// Markt-Liste und Aktionen gegen die echte Datenbank und ein nachgebautes Kickbase. Jeder Test läuft in
/// einer Transaktion, die nie abgeschlossen wird - die anderen Tests sehen davon nichts.
/// </summary>
[Collection(ApiCollection.Name)]
public class MarketTests(ApiFixture api) : IAsyncLifetime
{
    private const string LeagueId = ApiFixture.LeagueId;
    private const string Me = ApiFixture.AdminId;
    private const string MarketPath = $"/v4/leagues/{LeagueId}/market";

    // Spieler 1 biete ich selbst an (zwei Gebote), auf "x1" von Kickbase liegt ein Gebot von mir.
    private const string Market = """
        { "it": [
          { "i": "x1", "n": "Von Kickbase", "tid": "t1", "pos": 3, "mv": 5000000, "prc": 5000000, "ofc": 2, "exs": 3600,
            "uop": 5100000, "uoid": "o-3" },
          { "i": "x2", "n": "Von Ben", "tid": "t1", "pos": 2, "mv": 3000000, "prc": 3000000, "ofc": 0, "u": { "i": "m2", "n": "Ben" } },
          { "i": "p1", "n": "Spieler 1", "tid": "t1", "pos": 1, "mv": 1000000, "prc": 1200000, "ofc": 2,
            "u": { "i": "admin1", "n": "Anna Admin" },
            "ofs": [ { "u": "m2", "unm": "Ben", "uoid": "o-1", "uop": 900000 }, { "u": "m3", "unm": "Cem", "uoid": "o-2", "uop": 1300000 } ] }
        ] }
        """;

    private const string Squad = """
        { "it": [ { "i": "p1", "n": "Spieler 1", "tid": "t1", "pos": 1, "mv": 1000000 },
                  { "i": "p2", "n": "Spieler 2", "tid": "t1", "pos": 2, "mv": 2000000 } ] }
        """;

    private readonly StubKickbase _kickbase = new()
    {
        Answers =
        {
            [MarketPath] = Market,
            [$"/v4/leagues/{LeagueId}/squad"] = Squad,
            [$"/v4/leagues/{LeagueId}/me/budget"] = """{ "b": 10000000 }""",
        },
    };
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is null)
        {
            _db = api.CreateDbContext();
            await _db.Database.BeginTransactionAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task Scan_TellsKickbaseAndManagersApart()
    {
        var now = DateTimeOffset.UtcNow;
        _db.MarketScanResults.AddRange(
            Row("p1", now.AddHours(26)), Row("p2", null, "m2", "Ben"), Row("p3", null, Me, "Anna Admin"), Row("p1", now.AddMinutes(-5)));
        _db.OwnMarketOffers.Add(new OwnMarketOffer { UserId = Me, LeagueId = LeagueId, PlayerId = "p1", PlayerName = "Spieler 1", OfferPrice = 1_100_000 });
        _db.OwnMarketOffers.Add(new OwnMarketOffer { UserId = "m2", LeagueId = LeagueId, PlayerId = "p2", PlayerName = "Spieler 2", OfferPrice = 7 });
        await _db.SaveChangesAsync();

        var entries = (await Scan(openEnded: true)).ToDictionary(entry => entry.PlayerId);

        Assert.Equal(["p1", "p2", "p3"], entries.Keys.Order());
        // Alle drei gehören laut gespeichertem Kader mir - wer anbietet, entscheidet aber die Listung.
        Assert.Equal([(null, false, 1_100_000), ("Ben", false, null), ("Anna Admin", true, (int?)null)],
            entries.Values.OrderBy(entry => entry.PlayerId).Select(entry => (entry.OwnerManagerName, entry.IsMine, entry.OwnOfferPrice)));
        // In 26 Stunden liegt immer ein Update; ohne Ablauf gibt es keine Trennlinie.
        Assert.InRange(entries["p1"].LastValueUpdateAt!.Value, now, entries["p1"].ExpiresAt!.Value);
        Assert.Null(entries["p2"].LastValueUpdateAt);
    }

    [DatabaseFact]
    public async Task Scan_OlderApps_GetOnlyListingsWithExpiry()
    {
        _db.MarketScanResults.AddRange(Row("p1", DateTimeOffset.UtcNow.AddHours(2)), Row("p2", null, "m2", "Ben"));
        await _db.SaveChangesAsync();

        Assert.Equal(["p1"], (await Scan(openEnded: false)).Select(entry => entry.PlayerId));
    }

    [DatabaseFact]
    public async Task MySales_ShowOnlyMyPlayersWithTheBestOfferFirst()
    {
        var sale = Assert.Single(await Service().GetMySalesAsync(LeagueId, Me, default));

        Assert.Equal(("p1", "Verein", 1_000_000, 1_200_000), (sale.PlayerId, sale.TeamName, sale.MarketValue, sale.AskingPrice));
        Assert.Equal([("Cem", 1_300_000), ("Ben", 900_000)], sale.Offers.Select(offer => (offer.ManagerName, offer.Price)));
    }

    /// <summary>Der Worker gleicht Gebote nur jede Minute ab, nachts gar nicht - in der Markt-Liste stehen sie trotzdem sofort.</summary>
    [DatabaseFact]
    public async Task Scan_KnowsMyBidsRightAfterEachAction()
    {
        await AddListedPlayerAsync();
        MyBidIs(null);

        _kickbase.OnWrite = () => MyBidIs(5_200_000);
        await Service().PlaceOfferAsync(LeagueId, Me, "x1", 5_200_000, default);
        Assert.Equal((1, 5_200_000), await ScannedBid());

        _kickbase.OnWrite = () => MyBidIs(5_400_000);
        await Service().PlaceOfferAsync(LeagueId, Me, "x1", 5_400_000, default);
        Assert.Equal((1, 5_400_000), await ScannedBid());

        _kickbase.OnWrite = () => MyBidIs(null);
        await Service().WithdrawOfferAsync(LeagueId, Me, "x1", default);
        Assert.Equal((0, null), await ScannedBid());

        async Task<(int, int?)> ScannedBid()
        {
            var entry = Assert.Single(await Scan(openEnded: true));
            return (entry.OfferCount, entry.OwnOfferPrice);
        }
    }

    [DatabaseFact]
    public async Task Scan_KnowsMyBidOnAManagersPlayer_WhichNeverExpires()
    {
        _db.Players.Add(new Player { Id = "x2", Name = "Von Ben", TeamId = "t1" });
        _db.MarketScanResults.Add(Row("x2", null, "m2", "Ben"));
        await _db.SaveChangesAsync();
        _kickbase.OnWrite = () => _kickbase.Answers[MarketPath] =
            Market.Replace("\"prc\": 3000000, \"ofc\": 0", "\"prc\": 3000000, \"ofc\": 1, \"uop\": 3100000, \"uoid\": \"o-4\"");

        await Service().PlaceOfferAsync(LeagueId, Me, "x2", 3_100_000, default);

        var entry = Assert.Single(await Scan(openEnded: true));
        Assert.Equal((1, 3_100_000), (entry.OfferCount, entry.OwnOfferPrice));
        Assert.Null((await _db.OwnMarketOffers.SingleAsync(offer => offer.UserId == Me && offer.PlayerId == "x2")).ExpiresAt);
    }

    [DatabaseFact]
    public async Task Scan_KnowsPreparedBidsRightAfterSending()
    {
        await AddListedPlayerAsync();
        _db.PreparedBids.Add(new() { UserId = Me, LeagueId = LeagueId, PlayerId = "x1", Price = 5_200_000, CreatedAt = DateTimeOffset.UtcNow });
        await _db.SaveChangesAsync();
        MyBidIs(null);
        _kickbase.OnWrite = () => MyBidIs(5_200_000);

        var service = new PreparedBidService(_db, Service(), TimeProvider.System, NullLogger<PreparedBidService>.Instance);
        var response = await service.SendAsync(LeagueId, Me, ids: null, default);

        Assert.True(Assert.Single(response.Results).Ok);
        Assert.Equal(5_200_000, Assert.Single(await Scan(openEnded: true)).OwnOfferPrice);
    }

    /// <summary>An gespeicherten Geboten ohne Angebot erkennt der Worker, dass der Spieler verkauft ist ("Transfer geschafft").</summary>
    [DatabaseFact]
    public async Task MyBid_StaysStoredWhenTheListingIsOver()
    {
        await AddListedPlayerAsync();
        _db.OwnMarketOffers.Add(new OwnMarketOffer { UserId = Me, LeagueId = LeagueId, PlayerId = "x1", PlayerName = "Von Kickbase", OfferPrice = 5_100_000 });
        await _db.SaveChangesAsync();
        _kickbase.OnWrite = () => _kickbase.Answers[MarketPath] = """{ "it": [] }""";

        await Service().WithdrawOfferAsync(LeagueId, Me, "x1", default);

        Assert.True(await _db.OwnMarketOffers.AnyAsync(offer => offer.UserId == Me && offer.PlayerId == "x1"));
    }

    [DatabaseFact]
    public async Task AcceptOffer_SellsThePlayer()
    {
        _db.MarketScanResults.Add(Row("p1", null, Me, "Anna Admin"));
        await _db.SaveChangesAsync();

        await Service().AcceptOfferAsync(LeagueId, Me, "p1", "o-2", default);

        Assert.Equal([$"POST /v4/leagues/{LeagueId}/market/p1/offers/o-2/accept"], _kickbase.Writes);
        Assert.Equal(["p2", "p3"], await MySquad());
        Assert.Empty(await Scan(openEnded: true));
    }

    [DatabaseFact]
    public async Task DeclineOffer_KeepsThePlayer()
    {
        _db.MarketScanResults.Add(Row("p1", null, Me, "Anna Admin"));
        await _db.SaveChangesAsync();
        _kickbase.OnWrite = () => _kickbase.Answers[MarketPath] = Market.Replace("\"prc\": 1200000, \"ofc\": 2", "\"prc\": 1200000, \"ofc\": 1");

        await Service().DeclineOfferAsync(LeagueId, Me, "p1", "o-1", default);

        Assert.Equal([$"POST /v4/leagues/{LeagueId}/market/p1/offers/o-1/decline"], _kickbase.Writes);
        Assert.Equal(["p1", "p2", "p3"], await MySquad());
        Assert.Equal(1, Assert.Single(await Scan(openEnded: true)).OfferCount);
    }

    [DatabaseFact]
    public async Task RemoveListing_TakesThePlayerOffTheMarket()
    {
        _db.MarketScanResults.Add(Row("p1", null, Me, "Anna Admin"));
        await _db.SaveChangesAsync();

        await Service().RemoveListingAsync(LeagueId, Me, "p1", default);

        Assert.Equal([$"DELETE /v4/leagues/{LeagueId}/market/p1"], _kickbase.Writes);
        Assert.Empty(await Scan(openEnded: true));
        Assert.Equal(["p1", "p2", "p3"], await MySquad());
    }

    [DatabaseFact]
    public async Task SellToKickbase_AlsoWithoutListing()
    {
        await Service().SellToKickbaseAsync(LeagueId, Me, "p2", 2_000_000, default);

        Assert.Equal([$"POST /v4/leagues/{LeagueId}/market/p2/sell"], _kickbase.Writes);
        Assert.Equal(["p1", "p3"], await MySquad());
    }

    /// <summary>"p3" steht noch in unserem gespeicherten Kader, bei Kickbase aber nicht mehr.</summary>
    [DatabaseTheory]
    [InlineData("p2", 1_900_000, "2.000.000 €")]
    [InlineData("p3", 3_000_000, "nicht (mehr) in deinem Kader")]
    public async Task SellToKickbase_NeverSellsWhatWasNotConfirmed(string playerId, int price, string message)
    {
        var error = await Assert.ThrowsAsync<MarketActionException>(
            () => Service().SellToKickbaseAsync(LeagueId, Me, playerId, price, default));

        Assert.Equal(409, error.StatusCode);
        Assert.Contains(message, error.Message);
        Assert.Empty(_kickbase.Writes);
        Assert.Equal(["p1", "p2", "p3"], await MySquad());
    }

    [DatabaseFact]
    public async Task SellToKickbase_AfterAMarketValueUpdate_WorksWithTheNewValue()
    {
        await _db.Players.Where(p => p.Id == "p2").ExecuteUpdateAsync(p => p.SetProperty(x => x.MarketValue, 1_900_000));
        await Assert.ThrowsAsync<MarketActionException>(() => Service().SellToKickbaseAsync(LeagueId, Me, "p2", 1_900_000, default));

        var shown = (await Service().GetStateAsync(LeagueId, Me, "p2", default)).MarketValue;
        await Service().SellToKickbaseAsync(LeagueId, Me, "p2", shown, default);

        Assert.Single(_kickbase.Writes);
    }

    [DatabaseFact]
    public async Task DepartedManagers_LeaveSquadsAndTable()
    {
        foreach (var (id, name) in new[] { (Me, "Anna Admin"), ("weg", "Ausgetreten") })
        {
            _db.LeagueManagerStats.Add(new() { LeagueId = LeagueId, ManagerId = id, ManagerName = name });
            _db.ManagerMatchdayResults.Add(new() { LeagueId = LeagueId, ManagerId = id, ManagerName = name, MatchdayNumber = 1, Points = 100 });
        }

        _db.SquadMemberships.Add(new() { LeagueId = LeagueId, ManagerId = "weg", ManagerName = "Ausgetreten", PlayerId = "p1" });
        await _db.SaveChangesAsync();

        Assert.Equal(1, await _db.RemoveDepartedManagersAsync(LeagueId, [Me, "m2"], default));

        Assert.Equal(["p1", "p2", "p3"], await MySquad());
        var overview = await new LeagueOverviewController(_db) { ControllerContext = SignedIn() }.Get(LeagueId, default);
        var table = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(overview).Value).GetProperty("managers");
        Assert.Equal(["Anna Admin"], table.EnumerateArray().Select(manager => manager.GetProperty("managerName").GetString()));
    }

    private MarketActionService Service() => new(
        _db, new KickbaseApiClient(_kickbase), new MemoryCache(new MemoryCacheOptions()), TimeProvider.System, NullLogger<MarketActionService>.Instance);

    private async Task<IReadOnlyList<MarketScanController.MarketEntry>> Scan(bool openEnded)
    {
        var controller = new MarketScanController(_db, new PointsForecastService(_db, TimeProvider.System)) { ControllerContext = SignedIn() };
        return (await controller.GetScan(LeagueId, default, openEnded)).Value!;
    }

    private static ControllerContext SignedIn()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionAuthDefaults.UserIdClaim, Me)]));
        return new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };
    }

    /// <summary>"x1" steht auf dem Markt, gespeichert noch ohne Gebote.</summary>
    private async Task AddListedPlayerAsync()
    {
        _db.Players.Add(new Player { Id = "x1", Name = "Von Kickbase", TeamId = "t1" });
        _db.MarketScanResults.Add(Row("x1", DateTimeOffset.UtcNow.AddHours(1)));
        await _db.SaveChangesAsync();
    }

    /// <summary>Kickbases Markt besteht nur noch aus "x1", mit oder ohne Gebot von mir.</summary>
    private void MyBidIs(int? price)
    {
        var bid = price is null ? "\"ofc\": 0" : $"\"ofc\": 1, \"uop\": {price}, \"uoid\": \"o-3\"";
        _kickbase.Answers[MarketPath] =
            $$"""{ "it": [ { "i": "x1", "n": "Von Kickbase", "tid": "t1", "pos": 3, "mv": 5000000, "prc": 5000000, "exs": 3600, {{bid}} } ] }""";
    }

    private Task<List<string>> MySquad() => _db.SquadMemberships
        .Where(m => m.LeagueId == LeagueId && m.ManagerId == Me)
        .Select(m => m.PlayerId)
        .Order()
        .ToListAsync();

    private static MarketScanResult Row(string playerId, DateTimeOffset? expiresAt, string? sellerId = null, string? sellerName = null) => new()
    {
        LeagueId = LeagueId, PlayerId = playerId, Price = 1_000_000, ExpiresAt = expiresAt, SellerId = sellerId, SellerName = sellerName,
        ScannedAt = DateTimeOffset.UtcNow,
    };
}
