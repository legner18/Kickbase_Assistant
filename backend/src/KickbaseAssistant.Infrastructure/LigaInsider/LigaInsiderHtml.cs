using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>Gemeinsame Helfer für die LigaInsider-Seiten mit Aufstellung und Verletzten.</summary>
internal static partial class LigaInsiderHtml
{
    /// <summary>XPath-Bedingung "hat genau diese CSS-Klasse" (nicht nur als Teil eines Klassennamens).</summary>
    public static string HasClass(string className) =>
        $"contains(concat(' ', normalize-space(@class), ' '), ' {className} ')";

    /// <summary>Text ohne HTML-Entities, weiche Trennstriche und doppelte Leerzeichen; null, wenn leer.</summary>
    public static string? CleanText(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var decoded = (HtmlEntity.DeEntitize(text) ?? text).Replace("­", "");
        var cleaned = Whitespace().Replace(decoded, " ").Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>"/joshua-kimmich_5768/" wird zu "joshua-kimmich"; null für andere Adressen.</summary>
    public static string? PlayerSlug(string? href)
    {
        var match = PlayerUrl().Match(href?.Trim() ?? "");
        return match.Success ? match.Groups["slug"].Value.ToLowerInvariant() : null;
    }

    /// <summary>
    /// Vereins-Slug aus einem Wappen (".../images/teams/medium/fc-bayern-muenchen-wappen.png").
    /// Sucht in allen Attributen, falls der Pfad bei Lazy-Loading in data-src o. Ä. steht.
    /// </summary>
    public static string? TeamSlugFromCrest(HtmlNode? image)
    {
        if (image is null)
        {
            return null;
        }

        foreach (var attribute in image.Attributes)
        {
            var match = TeamCrest().Match(attribute.Value ?? "");
            if (match.Success)
            {
                return match.Groups["slug"].Value.ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>"1. FC Köln" wird zu "1-fc-koeln", wie LigaInsider seine Adressen bildet.</summary>
    public static string Slugify(string text)
    {
        var lower = text.ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var builder = new StringBuilder(lower.Length);
        foreach (var character in lower.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.IsAsciiLetterOrDigit(character) ? character : '-');
            }
        }

        return string.Join('-', builder.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
    }

    [GeneratedRegex(@"^(?:https?://(?:www\.)?ligainsider\.de)?/(?<slug>[^/_?#]+)_\d+/?$", RegexOptions.IgnoreCase)]
    private static partial Regex PlayerUrl();

    [GeneratedRegex(@"/images/teams/(?:[^/]+/)*(?<slug>[^/]+?)-wappen\.", RegexOptions.IgnoreCase)]
    private static partial Regex TeamCrest();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
