using KickbaseAssistant.Domain.Leagues;

namespace KickbaseAssistant.Domain.Market;

public enum BidProblem
{
    None,
    InvalidPrice,
    NotListed,
    OwnPlayer,
    BelowFloor,
}

/// <summary>Ergebnis der Prüfung eines Gebots, mit deutschem Text für die App.</summary>
public readonly record struct BidCheck(BidProblem Problem, string? Message, double BalanceAfter, double Floor)
{
    public bool IsValid => Problem == BidProblem.None;
}

/// <summary>
/// Reine Prüfung eines Gebots vor dem Abschicken (Phase 4), ohne DB/HTTP. Die 33-%-Grenze kommt aus
/// <see cref="BalanceGuardCalculator.CreditLimit"/>: der Kontostand darf nach allen offenen Geboten
/// nicht unter <c>−CreditLimit</c> fallen.
/// </summary>
public static class BidValidator
{
    /// <summary>Tiefster erlaubter Kontostand (≤ 0). "0 −" statt Vorzeichen, damit kein "-0" im JSON landet.</summary>
    public static double Floor(double teamValue, double balance) =>
        0 - BalanceGuardCalculator.CreditLimit(teamValue, balance);

    /// <param name="otherOpenOffersTotal">Summe meiner übrigen offenen Gebote - ohne ein schon
    /// vorhandenes eigenes Gebot auf diesen Spieler, das beim Ändern ersetzt wird.</param>
    public static BidCheck Check(
        int price, bool listed, bool isMine, double balance, double teamValue, double otherOpenOffersTotal)
    {
        var floor = Floor(teamValue, balance);
        var balanceAfter = balance - otherOpenOffersTotal - Math.Max(0, price);

        if (price <= 0)
        {
            return new BidCheck(BidProblem.InvalidPrice, "Das Gebot muss größer als 0 sein.", balanceAfter, floor);
        }

        if (!listed)
        {
            return new BidCheck(BidProblem.NotListed, "Der Spieler steht nicht (mehr) auf dem Transfermarkt.", balanceAfter, floor);
        }

        if (isMine)
        {
            return new BidCheck(BidProblem.OwnPlayer, "Auf eigene Spieler kann man nicht bieten.", balanceAfter, floor);
        }

        if (balanceAfter < floor)
        {
            return new BidCheck(
                BidProblem.BelowFloor,
                $"Das Gebot würde den Kontostand nach allen offenen Geboten auf {FormatEuro(balanceAfter)} drücken - erlaubt sind höchstens {FormatEuro(floor)} (33-%-Grenze).",
                balanceAfter,
                floor);
        }

        return new BidCheck(BidProblem.None, null, balanceAfter, floor);
    }

    private static readonly System.Globalization.NumberFormatInfo GermanNumbers = new()
    {
        NumberGroupSeparator = ".",
        NumberDecimalSeparator = ",",
        NegativeSign = "-",
    };

    /// <summary>Betrag wie in der App, z. B. "-1.250.000 €" - unabhängig von der Server-Kultur.</summary>
    public static string FormatEuro(double amount) => Math.Round(amount).ToString("N0", GermanNumbers) + " €";
}
