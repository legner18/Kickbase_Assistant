using System.Text.Json.Serialization;

namespace KickbaseAssistant.Infrastructure.Kickbase.Dtos;

/// <summary>
/// Field names confirmed live against GET /v4/leagues/{leagueId}/market on 2026-09-21. Unlike
/// the squad endpoint (single "n"), market listings split first/last name ("fn"/"n") - "n" alone
/// still matches the short display-name convention used elsewhere (Player.Name). "fn" only tells apart
/// players of one team who share that name (Player.FirstName).
/// </summary>
public class KickbaseMarketPlayerDto
{
    [JsonPropertyName("i")]
    public required string Id { get; set; }

    [JsonPropertyName("n")]
    public required string Name { get; set; }

    [JsonPropertyName("fn")]
    public string? FirstName { get; set; }

    [JsonPropertyName("tid")]
    public required string TeamId { get; set; }

    [JsonPropertyName("pos")]
    public int Position { get; set; }

    [JsonPropertyName("mv")]
    public int MarketValue { get; set; }

    [JsonPropertyName("prc")]
    public int Price { get; set; }

    [JsonPropertyName("p")]
    public int TotalPoints { get; set; }

    [JsonPropertyName("ap")]
    public int AveragePoints { get; set; }

    [JsonPropertyName("ofc")]
    public int OfferCount { get; set; }

    /// <summary>Sekunden bis zum Ablauf; fehlt bei Angeboten von Managern, siehe <see cref="EndsAt"/>.</summary>
    [JsonPropertyName("exs")]
    public int ExpiresInSeconds { get; set; }

    /// <summary>Eigenes Gebot auf diese Listung - live verifiziert am 2026-11-05 mit einem echten
    /// Gebot (Community-Spec nennt das Feld nicht); fehlt, wenn kein eigenes Gebot abgegeben ist.</summary>
    [JsonPropertyName("uop")]
    public int? UserOfferPrice { get; set; }

    /// <summary>Id meines Gebots (zum Zurückziehen) - Phase 4, aus Community-Clients, nicht live
    /// verifiziert. Fehlt ohne eigenes Gebot.</summary>
    [JsonPropertyName("uoid")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? UserOfferId { get; set; }

    /// <summary>Verkäufer; fehlt, wenn Kickbase selbst anbietet - Phase 4, nicht live verifiziert.</summary>
    [JsonPropertyName("u")]
    [JsonConverter(typeof(LenientSellerConverter))]
    public KickbaseMarketSellerDto? Seller { get; set; }

    /// <summary>Gebote anderer Manager, nur bei meinen eigenen Angeboten - Phase 4, nicht live verifiziert.</summary>
    [JsonPropertyName("ofs")]
    [JsonConverter(typeof(LenientOfferListConverter))]
    public List<KickbaseMarketOfferDto>? Offers { get; set; }

    /// <summary>Anbietender Manager; null, wenn Kickbase selbst anbietet.</summary>
    [JsonIgnore]
    public string? SellerId => Seller?.Id is { Length: > 0 } id && id != "0" ? id : null;

    [JsonIgnore]
    public string? SellerName => SellerId is null ? null : string.IsNullOrWhiteSpace(Seller?.Name) ? "Manager" : Seller.Name;

    /// <summary>
    /// Ablauf, gerechnet ab dem Abruf. Null bei Angeboten von Managern: die stehen ohne Frist auf dem
    /// Markt, bis der Manager sie zurücknimmt oder verkauft.
    /// </summary>
    public DateTimeOffset? EndsAt(DateTimeOffset loadedAt) =>
        SellerId is not null && ExpiresInSeconds <= 0 ? null : loadedAt.AddSeconds(ExpiresInSeconds);
}

public class KickbaseMarketSellerDto
{
    [JsonPropertyName("i")]
    public string? Id { get; set; }

    [JsonPropertyName("n")]
    public string? Name { get; set; }
}

public class KickbaseMarketOfferDto
{
    /// <summary>Id des bietenden Managers.</summary>
    [JsonPropertyName("u")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? UserId { get; set; }

    [JsonPropertyName("unm")]
    public string? UserName { get; set; }

    /// <summary>Id des Gebots - für Annehmen/Ablehnen.</summary>
    [JsonPropertyName("uoid")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? OfferId { get; set; }

    [JsonPropertyName("uop")]
    public int Price { get; set; }
}

public class KickbaseMarketResponseDto
{
    [JsonPropertyName("it")]
    public required List<KickbaseMarketPlayerDto> Players { get; set; }
}
