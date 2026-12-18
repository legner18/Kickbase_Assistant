namespace KickbaseAssistant.Domain.Players;

/// <summary>Stand einer Zeile in MarketScanResults, soweit ihn die Listung ändern kann.</summary>
public readonly record struct MarketScanRowState(
    string PlayerId, int Price, int OfferCount, DateTimeOffset? ExpiresAt, string? SellerId = null);

/// <param name="NewListings">Neu auf dem Markt und in diesem Lauf zu bewerten (höchstens so viele wie erlaubt, in Marktreihenfolge).</param>
/// <param name="DeferredCount">Weitere neue Spieler, die erst in einem der nächsten Läufe drankommen.</param>
/// <param name="GonePlayerIds">Nicht mehr auf dem Markt (verkauft oder zurückgezogen): ihre Zeilen fallen weg.</param>
/// <param name="ChangedListings">Weiter auf dem Markt, aber Preis, Zahl der Gebote, Ablauf oder Verkäufer haben sich geändert.</param>
public sealed record MarketScanUpdate(
    IReadOnlyList<MarketListingSnapshot> NewListings,
    int DeferredCount,
    IReadOnlyList<string> GonePlayerIds,
    IReadOnlyList<MarketListingSnapshot> ChangedListings)
{
    public bool IsEmpty => NewListings.Count == 0 && DeferredCount == 0 && GonePlayerIds.Count == 0 && ChangedListings.Count == 0;
}

/// <summary>
/// Vergleicht die Markt-Liste der App (MarketScanResults einer Liga) mit dem aktuellen Kickbase-Markt,
/// damit LiveMarketJob sie zwischen zwei Transfermarkt-Scans jede Minute nachführen kann: Neue
/// Angebote kommen dazu, verschwundene fallen weg, bei den übrigen werden Preis, Gebote, Ablauf und
/// Verkäufer übernommen. Reine Rechenlogik ohne DB und HTTP, wie MarketChangeDetector.
/// </summary>
public static class MarketScanSync
{
    /// <summary>
    /// Kleinere Abweichungen beim Ablauf zählen nicht: er wird bei jedem Abruf aus "Sekunden bis
    /// Ablauf" neu berechnet und wackelt um ein paar Sekunden - sonst würde jede Minute jede Zeile
    /// geschrieben.
    /// </summary>
    public static readonly TimeSpan ExpiryTolerance = TimeSpan.FromMinutes(1);

    /// <param name="rows">Bisherige Zeilen der Liga.</param>
    /// <param name="listings">Der aktuelle Markt der Liga.</param>
    /// <param name="maxNew">Höchstens so viele neue Spieler je Lauf (jeder kostet einen Kickbase-Aufruf).</param>
    public static MarketScanUpdate Plan(
        IReadOnlyCollection<MarketScanRowState> rows, IReadOnlyList<MarketListingSnapshot> listings, int maxNew)
    {
        var rowsByPlayer = rows.GroupBy(row => row.PlayerId).ToDictionary(group => group.Key, group => group.ToList());
        var current = listings.DistinctBy(listing => listing.PlayerId).ToList();
        var listed = current.Select(listing => listing.PlayerId).ToHashSet();

        var newListings = current.Where(listing => !rowsByPlayer.ContainsKey(listing.PlayerId)).ToList();
        var changed = current
            .Where(listing => rowsByPlayer.TryGetValue(listing.PlayerId, out var playerRows)
                && playerRows.Any(row => HasChanged(row, listing)))
            .ToList();
        var gone = rowsByPlayer.Keys.Where(playerId => !listed.Contains(playerId)).ToList();

        var toScore = newListings.Take(Math.Max(0, maxNew)).ToList();
        return new MarketScanUpdate(toScore, newListings.Count - toScore.Count, gone, changed);
    }

    public static bool HasChanged(MarketScanRowState row, MarketListingSnapshot listing) =>
        row.Price != listing.Price
        || row.OfferCount != listing.OfferCount
        || row.SellerId != listing.SellerId
        || ExpiryMoved(row.ExpiresAt, listing.ExpiresAt);

    /// <summary>Anderer Ablauf als bisher, Wackler unter <see cref="ExpiryTolerance"/> ausgenommen.</summary>
    public static bool ExpiryMoved(DateTimeOffset? before, DateTimeOffset? after) =>
        before is { } from && after is { } to ? (from - to).Duration() >= ExpiryTolerance : before != after;
}
