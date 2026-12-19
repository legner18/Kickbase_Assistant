namespace KickbaseAssistant.Domain.Market;

/// <summary>Gebot eines anderen Managers auf einen eigenen Spieler auf dem Transfermarkt.</summary>
/// <param name="OfferKey">Id des Gebots bei Kickbase; fehlt sie, Bieter und Betrag.</param>
public readonly record struct ReceivedOffer(
    string OfferKey, string PlayerId, string PlayerName, string BidderName, int Price, int MarketValue);

/// <summary>Eigenes Gebot, wie es zuletzt auf dem Markt stand.</summary>
/// <param name="ExpiresAt">Null bei Angeboten von Managern: die stehen ohne Frist auf dem Markt.</param>
/// <param name="SeenSince">Seit wann das Gebot in dieser Höhe bekannt ist; der Transfer liegt danach.</param>
public readonly record struct OwnBid(
    string PlayerId, string PlayerName, int OfferPrice, int MarketValue, DateTimeOffset? ExpiresAt, DateTimeOffset SeenSince);

/// <summary>Transfer aus dem Activity-Feed der Liga. Käufer fehlt beim Verkauf an Kickbase, Verkäufer beim Kauf von Kickbase.</summary>
public sealed record TransferActivity(
    string PlayerId, string PlayerName, DateTimeOffset OccurredAt, long Price, string? BuyerName, string? SellerName);

/// <summary>Eigenes Gebot, dessen Listung zu Ende ist und dessen Ausgang noch nicht feststeht.</summary>
public readonly record struct PendingTransferResult(OwnBid Bid, DateTimeOffset EndedAt);

public enum TransferOutcome
{
    Won,
    Lost,
}

/// <summary>Ausgang eines eigenen Gebots; <paramref name="Transfer"/> nur, wenn er im Activity-Feed stand.</summary>
public readonly record struct TransferResultDecision(TransferOutcome Outcome, TransferActivity? Transfer);

/// <summary>
/// Phase 4 "Neue Pushes": reine Entscheidungslogik für die Markt-Alarme von LiveMarketJob, ohne
/// DB/HTTP. Gebote bei Kickbase sind verdeckt - ob man überboten wurde, sieht man erst, wenn die
/// Listung endet. Deshalb gibt es kein "überboten", nur das Ergebnis.
/// </summary>
public static class MarketAlertDetector
{
    /// <summary>So lange wird auf den Transfer im Activity-Feed oder den Kader gewartet, bevor "kein Zuschlag" gilt.</summary>
    public static readonly TimeSpan ResultWaitTime = TimeSpan.FromMinutes(15);

    /// <summary>Gebote, deren Listung länger her ist (z. B. Konto lange nicht geladen), bekommen keinen Push mehr.</summary>
    public static readonly TimeSpan MaxResultAge = TimeSpan.FromHours(12);

    // Kickbase- und Server-Uhr laufen nicht exakt gleich.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(2);

    /// <summary>Gebote, die beim letzten Lauf noch nicht da waren.</summary>
    public static IReadOnlyList<ReceivedOffer> NewOffers(IReadOnlySet<string> previousKeys, IEnumerable<ReceivedOffer> current) =>
        current.Where(offer => !previousKeys.Contains(offer.OfferKey)).ToList();

    /// <summary>
    /// Eigene Gebote, deren Listung zu Ende ist. Ist das Gebot weg, der Spieler aber noch auf dem Markt,
    /// hat man es selbst zurückgezogen (oder der Verkäufer hat abgelehnt) - dafür gibt es keinen Push.
    /// </summary>
    /// <param name="previousBids">Eigene Gebote beim letzten Lauf.</param>
    /// <param name="currentBidPlayerIds">Spieler, auf die jetzt noch ein eigenes Gebot liegt.</param>
    /// <param name="listedPlayerIds">Alle Spieler, die jetzt auf dem Markt stehen.</param>
    public static IReadOnlyList<OwnBid> EndedBids(
        IEnumerable<OwnBid> previousBids, IReadOnlySet<string> currentBidPlayerIds, IReadOnlySet<string> listedPlayerIds, DateTimeOffset now) =>
        previousBids
            .Where(bid => !currentBidPlayerIds.Contains(bid.PlayerId)
                && !listedPlayerIds.Contains(bid.PlayerId)
                && (bid.ExpiresAt ?? now) > now - MaxResultAge)
            .ToList();

    /// <summary>
    /// Ausgang eines beendeten Gebots: zuerst über den Transfer im Activity-Feed (Käufer = ich →
    /// gekauft, sonst nicht), sonst über den Kader. Steht beides noch aus, null (später nochmal
    /// fragen) - bis <see cref="ResultWaitTime"/> um ist, dann gilt "kein Zuschlag".
    /// </summary>
    public static TransferResultDecision? DecideTransferResult(
        PendingTransferResult pending, string myName, IEnumerable<TransferActivity> transfers, bool isInMySquad, DateTimeOffset now)
    {
        var transfer = transfers
            .Where(t => t.PlayerId == pending.Bid.PlayerId && t.OccurredAt >= pending.Bid.SeenSince - ClockTolerance)
            .MaxBy(t => t.OccurredAt);
        if (transfer is not null)
        {
            return new TransferResultDecision(IsSameManager(transfer.BuyerName, myName) ? TransferOutcome.Won : TransferOutcome.Lost, transfer);
        }

        if (isInMySquad)
        {
            return new TransferResultDecision(TransferOutcome.Won, null);
        }

        return now - pending.EndedAt >= ResultWaitTime ? new TransferResultDecision(TransferOutcome.Lost, null) : null;
    }

    /// <summary>Transfers, an denen <paramref name="myName"/> weder als Käufer noch als Verkäufer beteiligt ist.</summary>
    public static IReadOnlyList<TransferActivity> TransfersOfOthers(IEnumerable<TransferActivity> transfers, string myName) =>
        transfers.Where(t => !IsSameManager(t.BuyerName, myName) && !IsSameManager(t.SellerName, myName)).ToList();

    // Der Activity-Feed nennt Manager nur beim Namen, nicht mit Id.
    private static bool IsSameManager(string? name, string myName) =>
        !string.IsNullOrWhiteSpace(name) && string.Equals(name.Trim(), myName.Trim(), StringComparison.OrdinalIgnoreCase);
}
