using System.Globalization;
using System.Text.RegularExpressions;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>
/// Erkennt LigaInsider-News mit der offiziellen Aufstellung eines Vereins (etwa eine Stunde vor dem
/// Anpfiff) und liest die Startelf aus dem Titel. Gesehen bei LigaInsider (Stand 12/2026):
/// /tsg-hoffenheim/10/aufstellung-der-tsg-hoffenheim-404807/ mit dem Titel "Startelf: Baumann –
/// Coufal, Hranáč, Hajdari, Bernardo – Prömel, Avdullahu, Burger – Kramarić – Asllani, Touré",
/// außerdem /1-fc-koeln/15/aufstellung-des-1-fc-koeln-408606/, /fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/
/// und älter /bayer-04-leverkusen/4/bayer-04-leverkusen-die-aufstellung-gegen-vfb-stuttgart-ist-da-365875/.
/// </summary>
public static partial class LigaInsiderLineupNews
{
    public const int StartingElevenSize = 11;
    private const int MaxNameLength = 40;

    /// <summary>Wörter im Slug, die eine voraussichtliche statt der offiziellen Aufstellung meinen.</summary>
    private static readonly string[] PredictionWords = ["voraussichtlich", "moeglich", "koennte", "wahrscheinlich", "prognose"];

    /// <summary>
    /// Ob die News eine offizielle Aufstellung meldet: Der Titel beginnt mit "Startelf:", oder der
    /// Titel-Slug der Adresse lautet wie LigaInsiders Aufstellungs-Meldungen ("aufstellung-der-…",
    /// "aufstellung-des-…", "aufstellung-vom-…", "die-aufstellung-…-ist-da").
    /// </summary>
    public static bool IsLineupNews(LigaInsiderNews news)
    {
        if (StartsWithStartingEleven(news.Title))
        {
            return true;
        }

        var match = NewsUrl().Match(news.Url);
        if (!match.Success)
        {
            return false;
        }

        var slug = match.Groups["title"].Value.ToLowerInvariant();
        return LineupSlug().IsMatch(slug) && !PredictionWords.Any(slug.Contains);
    }

    /// <summary>
    /// Verein der News aus dem ersten Teil der Adresse (/1-fc-koeln/15/…), wenn er in
    /// <see cref="LigaInsiderTeamMap"/> hinterlegt ist. Spieler-News (/{spieler}_{id}/…) haben keinen.
    /// </summary>
    public static bool TryGetClub(LigaInsiderNews news, out string kickbaseTeamName, out (string Slug, string Id) teamPage)
    {
        var match = NewsUrl().Match(news.Url);
        if (match.Success && match.Groups["team"].Success)
        {
            return LigaInsiderTeamMap.TryGetByTeamPageSlug(match.Groups["team"].Value, out kickbaseTeamName, out teamPage);
        }

        kickbaseTeamName = "";
        teamPage = default;
        return false;
    }

    /// <summary>
    /// Die elf Namen aus einem Titel "Startelf: Torwart – Abwehr – Mittelfeld – Sturm": Reihen durch
    /// Gedankenstrich getrennt (auch "-" mit Leerzeichen davor und danach), Spieler durch Komma. Null,
    /// wenn es nicht genau elf plausible Namen sind - dann liest der Aufrufer lieber die Vereinsseite,
    /// als falsch einzustufen.
    /// </summary>
    public static IReadOnlyList<string>? ParseStartingEleven(string? title)
    {
        var prefix = title is null ? Match.Empty : StartingElevenPrefix().Match(title);
        if (!prefix.Success)
        {
            return null;
        }

        var body = title![prefix.Length..].Trim().TrimEnd('.').TrimEnd();
        var names = LineSeparator().Split(body)
            .SelectMany(line => line.Split(','))
            .Select(name => name.Trim())
            .ToList();
        return names.Count == StartingElevenSize && names.All(IsPlausibleName) ? names : null;
    }

    /// <summary>Ob ein Text mit "Startelf:" beginnt (Groß-/Kleinschreibung egal).</summary>
    public static bool StartsWithStartingEleven(string? text) =>
        text is not null && StartingElevenPrefix().IsMatch(text);

    /// <summary>
    /// Nur Buchstaben (auch mit Akzenten), Leerzeichen, Punkt ("S. El Mala"), Bindestrich und
    /// Apostroph. Klammern, Ziffern oder Doppelpunkte deuten auf mehr als eine Namensliste hin.
    /// </summary>
    private static bool IsPlausibleName(string name) =>
        name.Length is > 1 and <= MaxNameLength
        && name.Any(char.IsLetter)
        && name.All(character => char.IsLetter(character)
            || character is ' ' or '.' or '-' or '\'' or '’'
            || CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark);

    [GeneratedRegex(@"^\s*Startelf\s*:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex StartingElevenPrefix();

    /// <summary>Gedankenstrich, Geviertstrich, Minus oder Bindestrich mit Leerzeichen auf beiden Seiten.</summary>
    [GeneratedRegex(@"\s*[–—−‒]\s*|\s+-\s+")]
    private static partial Regex LineSeparator();

    /// <summary>Adresse einer Vereins-News (/{verein}/{id}/{titel}-{news-id}/) oder Spieler-News (/{spieler}_{id}/…).</summary>
    [GeneratedRegex(
        @"^(?:https?://(?:www\.)?ligainsider\.de)?/(?:(?<team>[a-z0-9]+(?:-[a-z0-9]+)*)/\d+|[^/_]+_\d+)/(?<title>[^/]+)-\d+/?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex NewsUrl();

    [GeneratedRegex(@"(?:^|-)aufstellung-(?:der|des|vom)-|(?:^|-)die-aufstellung-(?:.+-)?ist-da(?:$|-)")]
    private static partial Regex LineupSlug();
}
