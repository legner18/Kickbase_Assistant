using System.Globalization;

namespace KickbaseAssistant.Domain.Market;

/// <summary>Titel und Text eines Markt-Pushs.</summary>
public readonly record struct AlertText(string Title, string Message);

/// <summary>Texte der Markt-Pushes aus Phase 4 (siehe <see cref="MarketAlertDetector"/>).</summary>
public static class MarketAlertTexts
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Mehr Transfers listet ein Push nicht einzeln auf.</summary>
    private const int MaxTransferLines = 6;

    public static AlertText OfferReceived(ReceivedOffer offer) => new(
        $"Neues Gebot auf {offer.PlayerName}",
        $"{offer.BidderName} bietet {Euro(offer.Price)} (Marktwert {Millions(offer.MarketValue)})");

    public static AlertText TransferResult(OwnBid bid, TransferResultDecision decision)
    {
        if (decision.Outcome == TransferOutcome.Won)
        {
            // Gebote sind verdeckt: man zahlt sein eigenes Gebot; der Feed nennt den tatsächlichen Preis.
            var price = decision.Transfer?.Price ?? bid.OfferPrice;
            return new($"Transfer geschafft: {bid.PlayerName}", $"{bid.PlayerName} gehört dir - für {Euro(price)}.");
        }

        var buyer = decision.Transfer?.BuyerName;
        var message = string.IsNullOrWhiteSpace(buyer)
            ? $"Dein Gebot von {Euro(bid.OfferPrice)} hat nicht gereicht."
            : $"{buyer} bekommt ihn für {Millions(decision.Transfer!.Price)}, dein Gebot: {Euro(bid.OfferPrice)}.";
        return new($"Kein Zuschlag: {bid.PlayerName}", message);
    }

    public static AlertText LeagueTransfers(string leagueName, IReadOnlyList<TransferActivity> transfers)
    {
        var lines = transfers.Take(MaxTransferLines).Select(TransferLine).ToList();
        if (transfers.Count > MaxTransferLines)
        {
            lines.Add($"… und {transfers.Count - MaxTransferLines} weitere");
        }

        var title = transfers.Count == 1 ? $"Transfer in {leagueName}" : $"{transfers.Count} Transfers in {leagueName}";
        return new(title, string.Join("\n", lines));
    }

    /// <summary>"Anna kauft Ole Knipser für 11,5 Mio." bzw. "… von Ben …" oder "Ben verkauft …".</summary>
    public static string TransferLine(TransferActivity transfer)
    {
        // Satzende: bei "Mio." ist der Punkt schon da.
        var price = Millions(transfer.Price).TrimEnd('.') + ".";
        if (string.IsNullOrWhiteSpace(transfer.BuyerName))
        {
            return $"{transfer.SellerName} verkauft {transfer.PlayerName} für {price}";
        }

        return string.IsNullOrWhiteSpace(transfer.SellerName)
            ? $"{transfer.BuyerName} kauft {transfer.PlayerName} für {price}"
            : $"{transfer.BuyerName} kauft {transfer.PlayerName} von {transfer.SellerName} für {price}";
    }

    /// <summary>"9.100.000 €"</summary>
    public static string Euro(long value) => value.ToString("#,0", German) + " €";

    /// <summary>"11,5 Mio."; unter einer Million der genaue Betrag.</summary>
    public static string Millions(long value) =>
        value >= 1_000_000 ? (value / 1_000_000d).ToString("0.#", German) + " Mio." : Euro(value);
}
