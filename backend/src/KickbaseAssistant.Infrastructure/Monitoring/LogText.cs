using System.Text.RegularExpressions;
using KickbaseAssistant.Infrastructure.Kickbase;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <summary>
/// Macht Log- und Fehlertexte fertig für den Admin-Bereich. Dort darf nichts Geheimes stehen, deshalb
/// fallen Abfrageteile von Adressen (bei den Wettquoten steht darin der Api-Schlüssel), lange
/// Zeichenfolgen (Tokens, Push-Schlüssel) und E-Mail-Adressen weg.
/// </summary>
public static partial class LogText
{
    public static string Clean(string text, int maxLength)
    {
        text = QueryString().Replace(text, "?…");
        text = EmailAddress().Replace(text, "<E-Mail>");
        text = LongToken().Replace(text, "…");
        text = text.Trim();
        return text.Length <= maxLength ? text : text[..(maxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>Was schiefging, in einem Satz und ohne Geheimnisse.</summary>
    public static string Describe(Exception exception, int maxLength)
    {
        var text = KickbaseApiClient.IsTimeout(exception) ? "Kickbase hat nicht rechtzeitig geantwortet."
            // "See the inner exception for details" hilft niemandem weiter.
            : exception is DbUpdateException ? exception.GetBaseException().Message
            : exception.Message;
        return Clean(text, maxLength);
    }

    [GeneratedRegex(@"(?<=[\w/])\?[\w.~%-]+=[^\s""')\]]*")]
    private static partial Regex QueryString();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex EmailAddress();

    /// <summary>Hex ab 32 oder Base64 ab 40 Zeichen; normale Wörter und Klassennamen sind kürzer.</summary>
    [GeneratedRegex(@"\b[0-9a-fA-F]{32,}\b|[A-Za-z0-9_+=-]{40,}")]
    private static partial Regex LongToken();
}
