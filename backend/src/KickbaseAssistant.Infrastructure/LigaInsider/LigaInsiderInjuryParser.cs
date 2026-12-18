using HtmlAgilityPack;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>Ein Eintrag der Seite "Verletzte und gesperrte Spieler".</summary>
/// <param name="TeamSlug">
/// Vereins-Slug aus dem Wappen ("fc-bayern-muenchen"). Weicht bei manchen Vereinen vom Slug der
/// Vereinsseite ab ("tsg-1899-hoffenheim"), deshalb über <see cref="LigaInsiderTeamMap.IsSameTeam"/> vergleichen.
/// </param>
/// <param name="TeamName">Vereinsname aus der Überschrift.</param>
/// <param name="PlayerName">Voller Name ("Joshua Kimmich").</param>
/// <param name="PlayerSlug">Name aus der Spieler-Adresse ohne Id ("joshua-kimmich").</param>
/// <param name="Reason">Grund laut Icon ("Verletzung", "Rote Karte" ...), getrimmt; leer, wenn keiner da ist.</param>
public record LigaInsiderInjury(string TeamSlug, string TeamName, string PlayerName, string? PlayerSlug, string Reason);

/// <param name="TeamCount">Gefundene Vereinsblöcke; 0 = Seitenaufbau unbekannt.</param>
public record LigaInsiderInjuryList(int TeamCount, IReadOnlyList<LigaInsiderInjury> Injuries);

/// <summary>
/// Liest ligainsider.de/bundesliga/verletzte-und-gesperrte-spieler/, Aufbau geprüft am 18.12.2026:
/// je Verein ein div.personal_table mit Wappen (div.leg_table_title .left_table_icon img) und
/// Vereinsname (h2), darin je Spieler ein div.small_table_row. Der Grund steht im alt-Text von
/// div.left_icon img, der Spieler im Link um div.left_title. Weitere Links einer Zeile (letzte
/// News) werden ignoriert, ebenso Zeilen ohne Spieler ("Derzeit keine verletzten ...").
/// </summary>
public static class LigaInsiderInjuryParser
{
    public static LigaInsiderInjuryList Parse(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var tables = document.DocumentNode.SelectNodes($"//div[{LigaInsiderHtml.HasClass("personal_table")}]");
        if (tables is null)
        {
            return new LigaInsiderInjuryList(0, []);
        }

        var teamCount = 0;
        var injuries = new List<LigaInsiderInjury>();
        foreach (var table in tables)
        {
            var crest = table.SelectSingleNode($".//div[{LigaInsiderHtml.HasClass("left_table_icon")}]//img");
            var teamName = LigaInsiderHtml.CleanText(table.SelectSingleNode(".//h2")?.InnerText)
                ?? LigaInsiderHtml.CleanText(crest?.GetAttributeValue("alt", ""));
            var teamSlug = LigaInsiderHtml.TeamSlugFromCrest(crest)
                ?? (teamName is null ? null : LigaInsiderHtml.Slugify(teamName));
            if (string.IsNullOrEmpty(teamSlug))
            {
                continue;
            }

            teamCount++;
            foreach (var row in table.SelectNodes($".//div[{LigaInsiderHtml.HasClass("small_table_row")}]") ?? Enumerable.Empty<HtmlNode>())
            {
                if (ReadRow(row, teamSlug, teamName ?? teamSlug) is { } injury)
                {
                    injuries.Add(injury);
                }
            }
        }

        return new LigaInsiderInjuryList(teamCount, injuries);
    }

    private static LigaInsiderInjury? ReadRow(HtmlNode row, string teamSlug, string teamName)
    {
        var title = row.SelectSingleNode($".//div[{LigaInsiderHtml.HasClass("left_title")}]");
        var playerName = LigaInsiderHtml.CleanText(title?.InnerText);
        if (title is null || playerName is null)
        {
            return null;
        }

        var link = title.Ancestors("a").FirstOrDefault();
        var reason = row.SelectSingleNode($".//div[{LigaInsiderHtml.HasClass("left_icon")}]//img");
        return new LigaInsiderInjury(
            teamSlug,
            teamName,
            playerName,
            LigaInsiderHtml.PlayerSlug(link?.GetAttributeValue("href", "")),
            LigaInsiderHtml.CleanText(reason?.GetAttributeValue("alt", "")) ?? "");
    }
}
