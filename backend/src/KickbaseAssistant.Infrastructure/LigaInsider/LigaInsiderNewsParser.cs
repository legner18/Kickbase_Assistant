using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

public record LigaInsiderNews(
    long Id, string Title, string Url, string? PlayerName, string? TeamName, string? TeamSlug, string? Category);

/// <summary>
/// Liest die News-Übersicht (ligainsider.de/bundesliga-news/uebersicht/), Aufbau geprüft am
/// 2026-12-16. Hängt absichtlich an keiner CSS-Klasse, sondern nur an den News-URLs
/// (/{spieler-slug}_{spieler-id}/{titel-slug}-{news-id}/) und den Bildpfaden: jede News besteht aus
/// mehreren Links mit derselben URL, dazwischen Spielerfoto, Vereinswappen und Kategorie-Icon.
/// Die Seite wird in Dokumentreihenfolge durchlaufen, Bilder gehören zur zuletzt gesehenen News.
/// </summary>
public static partial class LigaInsiderNewsParser
{
    private const string SiteUrl = "https://www.ligainsider.de";
    private const string EditorialSlug = "ligainsider";
    private const double MinimumTitleSimilarity = 0.5;

    public static IReadOnlyList<LigaInsiderNews> Parse(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var drafts = new List<Draft>();
        var draftsById = new Dictionary<long, Draft>();
        Draft? current = null;

        foreach (var node in document.DocumentNode.Descendants())
        {
            if (node.Name == "a")
            {
                var match = NewsUrlPattern().Match(node.GetAttributeValue("href", ""));
                if (!match.Success || !long.TryParse(match.Groups["id"].Value, out var id))
                {
                    current = null;
                    continue;
                }

                if (!draftsById.TryGetValue(id, out current))
                {
                    current = new Draft(id, match.Groups["path"].Value, match.Groups["player"].Value, match.Groups["title"].Value);
                    draftsById[id] = current;
                    drafts.Add(current);
                }

                if (!match.Groups["fragment"].Success)
                {
                    current.LinkTexts.Add(CleanText(node.InnerText));
                }
            }
            else if (node.Name == "img" && current is not null)
            {
                current.AddImage(node);
            }
        }

        return drafts.Select(draft => draft.ToNews()).ToList();
    }

    private static string CleanText(string text)
    {
        var decoded = (HtmlEntity.DeEntitize(text) ?? text).Replace("­", "");
        return WhitespacePattern().Replace(decoded, " ").Trim();
    }

    private static HashSet<string> Slugify(string text)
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

        return [.. builder.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries)];
    }

    private static string Humanize(string slug) =>
        string.Join(' ', slug.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));

    [GeneratedRegex(
        @"^(?:https?://(?:www\.)?ligainsider\.de)?(?<path>/(?<player>[^/_]+)_\d+/(?<title>[^/]+)-(?<id>\d+)/?)(?<fragment>#.*)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex NewsUrlPattern();

    [GeneratedRegex(@"/images/teams/(?:[^/]+/)*(?<slug>[^/]+?)-wappen\.", RegexOptions.IgnoreCase)]
    private static partial Regex TeamCrestPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();

    private sealed class Draft(long id, string path, string playerSlug, string titleSlug)
    {
        private string? _playerName;
        private string? _teamName;
        private string? _teamSlug;
        private string? _category;

        public List<string> LinkTexts { get; } = [];

        public void AddImage(HtmlNode image)
        {
            // Über alle Attribute statt nur "src": bei Lazy-Loading steht der echte Pfad in data-src o. Ä.
            var source = image.Attributes.Select(attribute => attribute.Value)
                .FirstOrDefault(value => value?.Contains("/images/", StringComparison.OrdinalIgnoreCase) == true);
            var label = CleanText(image.GetAttributeValue("alt", ""));
            if (source is null || label.Length == 0)
            {
                return;
            }

            if (source.Contains("/images/player/", StringComparison.OrdinalIgnoreCase))
            {
                _playerName ??= label;
            }
            else if (source.Contains("/images/teams/", StringComparison.OrdinalIgnoreCase))
            {
                _teamName ??= label;
                var crest = TeamCrestPattern().Match(source);
                _teamSlug ??= crest.Success ? crest.Groups["slug"].Value.ToLowerInvariant() : null;
            }
            else if (source.Contains("/images/icons/", StringComparison.OrdinalIgnoreCase))
            {
                _category ??= label;
            }
        }

        public LigaInsiderNews ToNews()
        {
            var url = SiteUrl + path;
            return playerSlug.Equals(EditorialSlug, StringComparison.OrdinalIgnoreCase)
                ? new LigaInsiderNews(id, FindTitle(), url, null, null, null, _category)
                : new LigaInsiderNews(id, FindTitle(), url, _playerName ?? Humanize(playerSlug), _teamName, _teamSlug, _category);
        }

        /// <summary>
        /// Mehrere Links zeigen auf dieselbe News (Foto, Titel, ggf. Anreißer). Der Titel ist der, der
        /// am besten zum Titel-Slug in der URL passt; passt keiner, wird der Slug selbst lesbar gemacht.
        /// </summary>
        private string FindTitle()
        {
            var slugWords = Slugify(titleSlug);
            var best = LinkTexts
                .Select(text => (Text: text, Similarity: Similarity(Slugify(text), slugWords)))
                .OrderByDescending(candidate => candidate.Similarity)
                .FirstOrDefault();

            return best.Similarity >= MinimumTitleSimilarity ? best.Text : Humanize(titleSlug);
        }

        private static double Similarity(HashSet<string> first, HashSet<string> second)
        {
            var union = first.Union(second).Count();
            return union == 0 ? 0 : first.Intersect(second).Count() / (double)union;
        }
    }
}
