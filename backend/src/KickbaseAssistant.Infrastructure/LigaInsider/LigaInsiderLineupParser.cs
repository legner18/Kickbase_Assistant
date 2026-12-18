using HtmlAgilityPack;

namespace KickbaseAssistant.Infrastructure.LigaInsider;

/// <summary>Ein Kandidat aus LigaInsiders voraussichtlicher Aufstellung.</summary>
/// <param name="Name">Angezeigter Name, oft nur der Nachname ("Urbig", "Luis Díaz").</param>
/// <param name="Slug">Voller Name aus der Spieler-Adresse ohne Id ("jonas-urbig"); null ohne Link.</param>
/// <param name="Slot">Position in der Aufstellung, 0-10 in Seitenreihenfolge.</param>
/// <param name="IndexInSlot">0 = Favorit für die Position, danach die Alternativen.</param>
/// <param name="CandidatesInSlot">Kandidaten für die Position; 1 = unumstritten.</param>
/// <param name="IconLabel">Status-Icon ("Angeschlagen", "Verletzt" ...); null = keins.</param>
public record LigaInsiderLineupCandidate(
    string Name, string? Slug, int Slot, int IndexInSlot, int CandidatesInSlot, string? IconLabel);

/// <summary>Voraussichtliche Aufstellung eines Vereins.</summary>
/// <param name="SlotCount">Gefundene Positionen (div.player_position_column); 0 = Seitenaufbau unbekannt.</param>
public record LigaInsiderLineup(int SlotCount, IReadOnlyList<LigaInsiderLineupCandidate> Candidates)
{
    public const int Positions = 11;

    public int FilledSlots => Candidates.Select(candidate => candidate.Slot).Distinct().Count();

    /// <summary>
    /// Genau 11 Positionen, jede mit mindestens einem Spieler. Alles andere spricht für einen
    /// geänderten Seitenaufbau - dann lieber gar nichts schreiben als sichere Starter als Bank.
    /// </summary>
    public bool IsComplete => SlotCount == Positions && FilledSlots == Positions;
}

/// <summary>
/// Liest die "voraussichtliche Aufstellung" einer Vereinsseite (ligainsider.de/{slug}/{id}/),
/// Aufbau geprüft am 18.12.2026: elf div.player_position_column. Ist eine Position umkämpft,
/// steht jeder Kandidat in einem eigenen div.sub_child - der erste (sichtbar) ist der Favorit, die
/// weiteren sind ausgeblendete Alternativen. Ist sie unumstritten, gibt es kein sub_child: Foto,
/// Status-Icon und Name stehen direkt in der Spalte. Name und Adresse kommen aus
/// div.player_name > a[itemprop=athlete], das Status-Icon aus dem alt-Text von div.bottom_icon > img
/// (leer = kein Icon).
/// </summary>
public static class LigaInsiderLineupParser
{
    public static LigaInsiderLineup Parse(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var columns = document.DocumentNode.SelectNodes($"//div[{LigaInsiderHtml.HasClass("player_position_column")}]");
        if (columns is null)
        {
            return new LigaInsiderLineup(0, []);
        }

        var candidates = new List<LigaInsiderLineupCandidate>();
        for (var slot = 0; slot < columns.Count; slot++)
        {
            var subChildren = columns[slot].SelectNodes($".//div[{LigaInsiderHtml.HasClass("sub_child")}]");
            IEnumerable<HtmlNode> playerNodes = subChildren is { Count: > 0 } ? subChildren : [columns[slot]];
            var players = playerNodes.Select(ReadPlayer).OfType<SlotPlayer>().ToList();

            for (var index = 0; index < players.Count; index++)
            {
                var player = players[index];
                candidates.Add(new LigaInsiderLineupCandidate(player.Name, player.Slug, slot, index, players.Count, player.IconLabel));
            }
        }

        return new LigaInsiderLineup(columns.Count, candidates);
    }

    private static SlotPlayer? ReadPlayer(HtmlNode node)
    {
        var link = node.SelectSingleNode($".//div[{LigaInsiderHtml.HasClass("player_name")}]//a[@itemprop='athlete']");
        var name = LigaInsiderHtml.CleanText(link?.InnerText);
        if (link is null || name is null)
        {
            return null;
        }

        var icon = node.SelectSingleNode($".//div[{LigaInsiderHtml.HasClass("bottom_icon")}]//img");
        return new SlotPlayer(
            name,
            LigaInsiderHtml.PlayerSlug(link.GetAttributeValue("href", "")),
            LigaInsiderHtml.CleanText(icon?.GetAttributeValue("alt", "")));
    }

    private sealed record SlotPlayer(string Name, string? Slug, string? IconLabel);
}
