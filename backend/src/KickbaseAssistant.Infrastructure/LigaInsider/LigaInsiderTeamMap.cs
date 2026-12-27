namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>
/// Kickbase and LigaInsider have their own, unrelated team-id schemes. Kickbase exposes a short
/// team name ("tn" on GET /v4/competitions/{id}/table, e.g. "Bayern") which this maps to
/// LigaInsider's team-page slug and numeric id (ligainsider.de/{Slug}/{Id}/), confirmed live on
/// 2026-09-21 against the current 1. Bundesliga season. Revisit this list after every
/// promotion/relegation (end of season).
/// </summary>
public static class LigaInsiderTeamMap
{
    public const string SiteUrl = "https://www.ligainsider.de";

    private static readonly Dictionary<string, (string Slug, string Id)> ByKickbaseTeamName = new()
    {
        ["Bayern"] = ("fc-bayern-muenchen", "1"),
        ["Dortmund"] = ("borussia-dortmund", "14"),
        ["Leipzig"] = ("rb-leipzig", "1311"),
        ["Stuttgart"] = ("vfb-stuttgart", "12"),
        ["Hoffenheim"] = ("tsg-hoffenheim", "10"),
        ["Leverkusen"] = ("bayer-04-leverkusen", "4"),
        ["Freiburg"] = ("sc-freiburg", "18"),
        ["Frankfurt"] = ("eintracht-frankfurt", "3"),
        ["Augsburg"] = ("fc-augsburg", "21"),
        ["Mainz"] = ("1-fsv-mainz-05", "17"),
        ["Union Berlin"] = ("1-fc-union-berlin", "1246"),
        ["M'gladbach"] = ("borussia-moenchengladbach", "5"),
        ["Hamburg"] = ("hamburger-sv", "9"),
        ["Köln"] = ("1-fc-koeln", "15"),
        ["Bremen"] = ("sv-werder-bremen", "2"),
        ["Schalke"] = ("fc-schalke-04", "13"),
        ["Elversberg"] = ("sv-07-elversberg", "1331"),
        ["Paderborn"] = ("sc-paderborn-07", "1249"),
    };

    public static bool TryGetTeamPage(string kickbaseTeamName, out (string Slug, string Id) teamPage) =>
        ByKickbaseTeamName.TryGetValue(kickbaseTeamName, out teamPage);

    /// <summary>Adresse der Vereinsseite mit der voraussichtlichen Aufstellung; null, wenn der Verein nicht hinterlegt ist.</summary>
    public static string? TeamPageUrl(string? kickbaseTeamName) =>
        kickbaseTeamName is not null && TryGetTeamPage(kickbaseTeamName, out var teamPage)
            ? $"{SiteUrl}/{teamPage.Slug}/{teamPage.Id}/"
            : null;

    public static bool IsKnownSlug(string slug) => ByKickbaseTeamName.Values.Any(teamPage => teamPage.Slug == slug);

    /// <summary>
    /// Umkehrung von <see cref="TryGetTeamPage"/>: Kickbase-Kurzname und Vereinsseite zum Slug aus einer
    /// LigaInsider-Adresse ("1-fc-koeln" aus /1-fc-koeln/15/...). Nur exakt hinterlegte Slugs.
    /// </summary>
    public static bool TryGetByTeamPageSlug(string slug, out string kickbaseTeamName, out (string Slug, string Id) teamPage)
    {
        foreach (var (name, page) in ByKickbaseTeamName)
        {
            if (string.Equals(page.Slug, slug, StringComparison.OrdinalIgnoreCase))
            {
                kickbaseTeamName = name;
                teamPage = page;
                return true;
            }
        }

        kickbaseTeamName = "";
        teamPage = default;
        return false;
    }

    /// <summary>Alle hinterlegten Vereinsseiten.</summary>
    public static IReadOnlyCollection<(string Slug, string Id)> TeamPages => ByKickbaseTeamName.Values;

    /// <summary>
    /// Ob zwei LigaInsider-Slugs denselben Verein meinen. Die Wappen (z. B. auf der Seite der
    /// Verletzten) heißen bei manchen Vereinen anders als die Vereinsseite: "tsg-1899-hoffenheim"
    /// gegen "tsg-hoffenheim", "fsv-mainz-05" gegen "1-fsv-mainz-05", "1fc-union-berlin" gegen
    /// "1-fc-union-berlin" (Stand 12/2026). Verglichen werden deshalb nur die Buchstaben.
    /// </summary>
    public static bool IsSameTeam(string teamPageSlug, string otherSlug)
    {
        var letters = LettersOnly(teamPageSlug);
        return letters.Length > 0 && letters == LettersOnly(otherSlug);
    }

    private static string LettersOnly(string slug) =>
        new([.. slug.ToLowerInvariant().Where(char.IsAsciiLetterLower)]);
}
