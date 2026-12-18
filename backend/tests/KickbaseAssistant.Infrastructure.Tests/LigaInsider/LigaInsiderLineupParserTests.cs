using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderLineupParserTests
{
    // Nachgebaut nach dem Aufbau der echten Vereinsseite vom 18.12.2026, Namen erfunden: unumstrittene
    // Positionen ohne sub_child, umkämpfte mit je einem sub_child pro Kandidat.
    private static string PlayerMarkup(string name, string slug, int id, string? icon) =>
        $"""
        <div class="player_position_photo"><a href="/{slug}_{id}/"><img class="img-circle" src="https://cdn.ligainsider.de/images/player/team/minor/{slug}.jpg" alt=""></a></div>
        <div class="player_tags"><img src="https://cdn.ligainsider.de//images/rating/note-20.png" alt=""><div class="tags_info note_color_20"><span class="text-center">3,<small>0</small></span></div></div>
        <div class="bottom_icon">{(icon is null ? "<img  width=\"\" height=\"\" />" : $"<img src=\"https://cdn.ligainsider.de//images/icons/new/small/status.png\" alt=\"{icon}\" width=\"20\" height=\"20\" />")}</div>
        <div class="color_box boost_box" style="display: none"><img src="https://cdn.ligainsider.de/images/boost_new/1.png" alt=""></div>
        <div class="tags_boost"><img src="https://cdn.ligainsider.de//images/boost.png" alt="boost"><span style="">5%</span></div>
        <div class="player_name"><a href="/{slug}_{id}/" itemprop="athlete">{name}</a></div>
        <div class="color_box"><span class="green"></span><span class="red"></span></div>
        """;

    private static string Single(string name, string slug, int id, string? icon = null) =>
        $"""<div class="player_position_column    ">{PlayerMarkup(name, slug, id, icon)}</div>""";

    private static string Contested(params (string Name, string Slug, int Id, string? Icon)[] players) =>
        "<div class=\"player_position_column    player_position_down\">"
        + string.Concat(players.Select((player, index) =>
            $"""<div class="sub_child" style="display: {(index == 0 ? "block" : "none")};">"""
            + $"""<div class="player_no rund img-circle"><div class="next_sub"><span class="next_sub_button"></span></div></div>"""
            + PlayerMarkup(player.Name, player.Slug, player.Id, player.Icon)
            + "</div>"))
        + "</div>";

    private static string Page(params string[] columns) =>
        $"""
        <html><body>
        <h2>Voraussichtliche Aufstellung</h2>
        <div class="player_position_row  text-center">{string.Concat(columns)}</div>
        <script>jQuery(this).parents('.player_position_column');</script>
        </body></html>
        """;

    private static string FullPage() => Page(
        Single("Torwart", "tom-torwart", 1),
        Single("Links", "lars-links", 2),
        Contested(("Innen", "ingo-innen", 3, null), ("Ersatz", "erik-ersatz", 4, null)),
        Single("Mitte", "max-mitte", 5, "Angeschlagen"),
        Contested(("Rechts", "rene-rechts", 6, null), ("Zwei", "zeno-zwei", 7, null), ("Drei", "dirk-drei", 8, null)),
        Single("Sechser", "sven-sechser", 9),
        Single("Achter", "anton-achter", 10),
        Single("Zehner", "zack-zehner", 11),
        Contested(("Flügel", "felix-fluegel", 12, null), ("Joker", "jan-joker", 13, "Fraglich")),
        Single("Spitze", "sam-spitze", 14),
        Single("Knipser", "kai-knipser", 15));

    [Fact]
    public void Position_without_sub_child_yields_its_only_player()
    {
        var lineup = LigaInsiderLineupParser.Parse(Page(Single("Beispiel", "max-beispiel", 100)));

        var player = Assert.Single(lineup.Candidates);
        Assert.Equal(new LigaInsiderLineupCandidate("Beispiel", "max-beispiel", 0, 0, 1, null), player);
        Assert.Equal(1, lineup.SlotCount);
    }

    [Fact]
    public void Contested_position_lists_favorite_first_then_hidden_alternates()
    {
        var lineup = LigaInsiderLineupParser.Parse(Page(
            Single("Torwart", "tom-torwart", 1),
            Contested(("Rechts", "rene-rechts", 6, null), ("Zwei", "zeno-zwei", 7, null), ("Drei", "dirk-drei", 8, null))));

        var slot = lineup.Candidates.Where(candidate => candidate.Slot == 1).ToList();
        Assert.Equal(["Rechts", "Zwei", "Drei"], slot.Select(candidate => candidate.Name));
        Assert.Equal([0, 1, 2], slot.Select(candidate => candidate.IndexInSlot));
        Assert.All(slot, candidate => Assert.Equal(3, candidate.CandidatesInSlot));
        Assert.Equal("zeno-zwei", slot[1].Slug);
    }

    [Fact]
    public void Status_icon_comes_from_alt_text_and_empty_icon_means_none()
    {
        var lineup = LigaInsiderLineupParser.Parse(FullPage());
        var byName = lineup.Candidates.ToDictionary(candidate => candidate.Name);

        Assert.Equal("Angeschlagen", byName["Mitte"].IconLabel);
        Assert.Equal("Fraglich", byName["Joker"].IconLabel);
        Assert.Null(byName["Torwart"].IconLabel);
        Assert.Null(byName["Flügel"].IconLabel);
    }

    [Fact]
    public void Full_page_has_eleven_positions_including_the_uncontested_ones()
    {
        var lineup = LigaInsiderLineupParser.Parse(FullPage());

        Assert.True(lineup.IsComplete);
        Assert.Equal(11, lineup.FilledSlots);
        Assert.Equal(15, lineup.Candidates.Count);
        Assert.Equal(
            ["Torwart", "Links", "Innen", "Mitte", "Rechts", "Sechser", "Achter", "Zehner", "Flügel", "Spitze", "Knipser"],
            lineup.Candidates.Where(candidate => candidate.IndexInSlot == 0).Select(candidate => candidate.Name));
        Assert.Equal(8, lineup.Candidates.Count(candidate => candidate.CandidatesInSlot == 1));
    }

    [Fact]
    public void Position_without_readable_player_makes_the_lineup_incomplete()
    {
        var lineup = LigaInsiderLineupParser.Parse(Page(
            Enumerable.Range(1, 10).Select(i => Single($"Spieler {i}", $"spieler-{i}", i))
                .Append("""<div class="player_position_column"><div class="player_name"></div></div>""")
                .ToArray()));

        Assert.Equal(11, lineup.SlotCount);
        Assert.Equal(10, lineup.FilledSlots);
        Assert.False(lineup.IsComplete);
    }

    [Fact]
    public void Names_are_decoded_and_cleaned()
    {
        var lineup = LigaInsiderLineupParser.Parse(Page(Single("  M&uuml;ller-Lo&shy;renz\n ", "jan-mueller-lorenz", 7)));

        Assert.Equal("Müller-Lorenz", Assert.Single(lineup.Candidates).Name);
    }

    [Fact]
    public void Page_without_lineup_returns_nothing()
    {
        var lineup = LigaInsiderLineupParser.Parse("<html><body><div class=\"player_position_photo\"></div></body></html>");

        Assert.Equal(0, lineup.SlotCount);
        Assert.Empty(lineup.Candidates);
        Assert.False(lineup.IsComplete);
    }
}
