using HtmlAgilityPack;
using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <param name="TeamName">Verein laut Überschrift ("1. FC Köln").</param>
/// <param name="PlayerName">Meist nur der Nachname.</param>
/// <param name="IsMain">Fett gedruckt: Hauptschütze.</param>
public record LigaInsiderSetPieceTaker(string TeamName, SetPieceKind Kind, string PlayerName, bool IsMain);

/// <param name="TeamCount">Vereine mit mindestens einem Schützen; 0 = Seitenaufbau unbekannt.</param>
public record LigaInsiderSetPieceList(int TeamCount, IReadOnlyList<LigaInsiderSetPieceTaker> Takers);

/// <summary>
/// Liest LigaInsiders Übersicht der Standardschützen, Aufbau geprüft am 27.12.2026: im Artikeltext
/// (div mit itemprop="articleBody") je Verein ein h3 und darunter ein Absatz mit den Zeilen "Ecken- und
/// Freistoßflanken:", "Direkter Freistoß:" und "Elfmeter:". Namen stehen mit Komma getrennt,
/// Hauptschützen fett, "offen" heißt: noch niemand.
/// </summary>
public static class LigaInsiderSetPieceParser
{
    public static LigaInsiderSetPieceList Parse(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var takers = new List<LigaInsiderSetPieceTaker>();
        foreach (var heading in document.DocumentNode.SelectNodes("//div[@itemprop='articleBody']//h3") ?? Enumerable.Empty<HtmlNode>())
        {
            var teamName = LigaInsiderHtml.CleanText(heading.InnerText);
            for (var node = heading.NextSibling; teamName is not null && node is not null && node.Name != "h3"; node = node.NextSibling)
            {
                // Nach der Liste folgt noch Text über dieselben Spieler.
                if (node.Name == "p" && ReadList(node, teamName, takers))
                {
                    break;
                }
            }
        }

        return new LigaInsiderSetPieceList(takers.Select(taker => taker.TeamName).Distinct().Count(), takers);
    }

    /// <summary>False, wenn der Absatz keine Liste ist.</summary>
    private static bool ReadList(HtmlNode paragraph, string teamName, List<LigaInsiderSetPieceTaker> takers)
    {
        var isList = false;
        SetPieceKind? kind = null;
        foreach (var node in paragraph.ChildNodes)
        {
            if (node.Name == "br")
            {
                kind = null;
                continue;
            }

            var text = LigaInsiderHtml.CleanText(node.InnerText) ?? "";
            var colon = text.IndexOf(':');
            if (kind is null && colon >= 0)
            {
                kind = KindOf(text);
                isList |= kind is not null;
                text = text[(colon + 1)..];
            }

            if (kind is not { } known)
            {
                continue;
            }

            foreach (var name in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!name.Equals("offen", StringComparison.OrdinalIgnoreCase)
                    && !takers.Any(taker => taker.TeamName == teamName && taker.Kind == known && taker.PlayerName == name))
                {
                    takers.Add(new LigaInsiderSetPieceTaker(teamName, known, name, node.Name is "b" or "strong"));
                }
            }
        }

        return isList;
    }

    private static SetPieceKind? KindOf(string line) =>
        line.StartsWith("Elfmeter", StringComparison.OrdinalIgnoreCase) ? SetPieceKind.Penalty
        : line.StartsWith("Direkte", StringComparison.OrdinalIgnoreCase) ? SetPieceKind.FreeKick
        : line.StartsWith("Ecke", StringComparison.OrdinalIgnoreCase) ? SetPieceKind.Corner
        : null;
}
