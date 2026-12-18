using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;

namespace KickbaseAssistant.Infrastructure.Market;

/// <summary>Fehler einer Markt-Aktion mit HTTP-Status und deutschem Text für die App.</summary>
public class MarketActionException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public record IncomingOffer(string OfferId, string? ManagerId, string ManagerName, int Price);

public record MyOffer(string OfferId, int Price);

/// <summary>Ein Eintrag des Live-Transfermarkts, aus <see cref="KickbaseMarketPlayerDto"/>.</summary>
/// <param name="ExpiresAt">Null bei Angeboten von Managern: die stehen ohne Frist auf dem Markt.</param>
public record MarketListing(
    string PlayerId,
    string Name,
    string TeamId,
    int Position,
    int MarketValue,
    int Price,
    DateTimeOffset? ExpiresAt,
    int OfferCount,
    string? SellerId,
    string? SellerName,
    MyOffer? MyOffer,
    IReadOnlyList<IncomingOffer> Offers)
{
    public static MarketListing From(KickbaseMarketPlayerDto dto, DateTimeOffset now) => new(
        dto.Id,
        dto.Name,
        dto.TeamId,
        dto.Position,
        dto.MarketValue,
        dto.Price,
        dto.EndsAt(now),
        dto.OfferCount,
        dto.SellerId,
        dto.SellerName,
        dto.UserOfferPrice is > 0 ? new MyOffer(dto.UserOfferId ?? "", dto.UserOfferPrice.Value) : null,
        [.. (dto.Offers ?? [])
            .Where(offer => !string.IsNullOrEmpty(offer.OfferId))
            .Select(offer => new IncomingOffer(offer.OfferId!, offer.UserId, offer.UserName ?? BidderFallback(offer), offer.Price))]);

    private static string BidderFallback(KickbaseMarketOfferDto offer) =>
        offer.UserId is null or "" or "0" ? "Kickbase" : "Unbekannt";
}

public record BudgetInfo(double Balance, double TeamValue, double Floor, double OpenOffersTotal, double BalanceAfterOffers);

/// <summary>
/// Live-Markt und Kontostand eines Benutzers in einer Liga zu einem Zeitpunkt. Der Teamwert kommt
/// aus dem gespeicherten eigenen Kader (Summe der Marktwerte) - Kickbase liefert ihn nur über die
/// Rangliste, ein weiterer Abruf je Aktion lohnt nicht.
/// </summary>
public class MarketSnapshot(
    string leagueId,
    string userId,
    IReadOnlyList<MarketListing> listings,
    double balance,
    double teamValue,
    IReadOnlySet<string> ownPlayerIds)
{
    private readonly Dictionary<string, MarketListing> byPlayerId = listings
        .GroupBy(listing => listing.PlayerId)
        .ToDictionary(group => group.Key, group => group.First());

    public string LeagueId { get; } = leagueId;
    public string UserId { get; } = userId;
    public double Balance { get; } = balance;
    public double TeamValue { get; } = teamValue;
    public IReadOnlySet<string> OwnPlayerIds { get; } = ownPlayerIds;
    public IReadOnlyCollection<MarketListing> Listings => byPlayerId.Values;

    public MarketListing? Find(string playerId) => byPlayerId.GetValueOrDefault(playerId);

    /// <summary>Mein Spieler: im gespeicherten Kader oder von mir angeboten.</summary>
    public bool IsMine(string playerId) =>
        OwnPlayerIds.Contains(playerId) || Find(playerId)?.SellerId == UserId;

    /// <summary>Was ich selbst anbiete.</summary>
    public IEnumerable<MarketListing> MySales => byPlayerId.Values.Where(listing => listing.SellerId == UserId);

    public double OpenOffersTotal => byPlayerId.Values
        .Where(listing => listing.SellerId != UserId)
        .Sum(listing => (double)(listing.MyOffer?.Price ?? 0));

    public BudgetInfo Budget
    {
        get
        {
            var open = OpenOffersTotal;
            return new BudgetInfo(Balance, TeamValue, BidValidator.Floor(TeamValue, Balance), open, Balance - open);
        }
    }

    /// <summary>Prüft ein Gebot; ein vorhandenes eigenes Gebot auf denselben Spieler wird ersetzt.</summary>
    public BidCheck CheckBid(string playerId, int price)
    {
        var listing = Find(playerId);
        var others = OpenOffersTotal - (listing?.MyOffer?.Price ?? 0);
        return BidValidator.Check(price, listing is not null, IsMine(playerId), Balance, TeamValue, others);
    }

    /// <summary>Nach einem erfolgreichen Gebot im Sammelversand: damit zählt es für die nächsten Prüfungen mit.</summary>
    public void RecordMyOffer(string playerId, int price)
    {
        if (Find(playerId) is { } listing)
        {
            byPlayerId[playerId] = listing with { MyOffer = new MyOffer(listing.MyOffer?.OfferId ?? "", price) };
        }
    }
}

/// <summary>Eigener Spieler auf dem Transfermarkt mit allen Geboten - Form wie MySale der App.</summary>
public record MySale(
    string PlayerId,
    string PlayerName,
    int Position,
    string TeamId,
    string? TeamName,
    int MarketValue,
    int AskingPrice,
    IReadOnlyList<IncomingOffer> Offers);

/// <summary>Live-Stand eines Spielers auf dem Transfermarkt - Form wie MarketPlayerState der App.</summary>
public record MarketPlayerState(
    string PlayerId,
    string PlayerName,
    int MarketValue,
    bool Listed,
    int? AskingPrice,
    DateTimeOffset? ExpiresAt,
    int OfferCount,
    bool IsMine,
    string? SellerName,
    MyOffer? MyOffer,
    IReadOnlyList<IncomingOffer> IncomingOffers,
    BudgetInfo Budget);
