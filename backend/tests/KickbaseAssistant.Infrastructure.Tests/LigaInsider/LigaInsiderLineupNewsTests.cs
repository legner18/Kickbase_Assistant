using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderLineupNewsTests
{
    private const string StPauliTitle =
        "Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage";

    private const string HoffenheimTitle =
        "Startelf: Baumann – Coufal, Hranáč, Hajdari, Bernardo – Prömel, Avdullahu, Burger – Kramarić – Asllani, Touré";

    private static LigaInsiderNews News(string url, string title) =>
        new(400000, title, url, null, null, null, null);

    [Fact]
    public void Starting_eleven_is_read_line_by_line_with_accents()
    {
        var names = LigaInsiderLineupNews.ParseStartingEleven(StPauliTitle);

        Assert.Equal(
            ["Vasilj", "Dźwigała", "Wahl", "Mets", "Pyrka", "Fujita", "Smith", "Sands", "Ritzka", "Jones", "Pereira Lage"],
            names);
    }

    [Fact]
    public void Starting_eleven_with_a_single_player_in_a_line_is_read()
    {
        var names = LigaInsiderLineupNews.ParseStartingEleven(HoffenheimTitle);

        Assert.NotNull(names);
        Assert.Equal(11, names.Count);
        Assert.Equal("Kramarić", names[8]);
        Assert.Equal("Touré", names[10]);
    }

    [Theory]
    [InlineData("Startelf: A. Torwart - Abwehr, Zwei, Drei, Vier - Mitte, Sechs, Sieben - Acht, Neun, Zehn")]
    [InlineData("Startelf: A. Torwart—Abwehr, Zwei, Drei, Vier—Mitte, Sechs, Sieben—Acht, Neun, Zehn")]
    [InlineData("Startelf: A. Torwart–Abwehr,Zwei,Drei,Vier – Mitte, Sechs, Sieben – Acht, Neun, Zehn.")]
    [InlineData("startelf : A. Torwart – Abwehr, Zwei, Drei, Vier – Mitte, Sechs, Sieben – Acht, Neun, Zehn")]
    public void Dash_variants_and_spacing_are_accepted(string title)
    {
        var names = LigaInsiderLineupNews.ParseStartingEleven(title);

        Assert.Equal(["A. Torwart", "Abwehr", "Zwei", "Drei", "Vier", "Mitte", "Sechs", "Sieben", "Acht", "Neun", "Zehn"], names);
    }

    [Fact]
    public void Initials_and_hyphenated_names_stay_one_name()
    {
        var names = LigaInsiderLineupNews.ParseStartingEleven(
            "Startelf: Schwäbe – Sebulonsen, Özkacar-Kaya, Hübers, Lund – Martel, Huseinbašić, Kainz – S. El Mala, Bülter, O'Neill");

        Assert.NotNull(names);
        Assert.Contains("S. El Mala", names);
        Assert.Contains("Özkacar-Kaya", names);
        Assert.Contains("O'Neill", names);
    }

    [Theory]
    [InlineData("Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones")]
    [InlineData("Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage, Saad")]
    [InlineData("Startelf: Vasilj – Dźwigała, , Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage")]
    [InlineData("Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage (3-5-2)")]
    [InlineData("Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Bank: Saad")]
    [InlineData("Aufstellung vom FC St. Pauli")]
    [InlineData("Voraussichtliche Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_but_exactly_eleven_plausible_names_is_rejected(string? title)
    {
        Assert.Null(LigaInsiderLineupNews.ParseStartingEleven(title));
    }

    [Theory]
    [InlineData("https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/")]
    [InlineData("https://www.ligainsider.de/tsg-hoffenheim/10/aufstellung-der-tsg-hoffenheim-404807/")]
    [InlineData("https://www.ligainsider.de/1-fc-koeln/15/aufstellung-des-1-fc-koeln-408606/")]
    [InlineData("https://www.ligainsider.de/bayer-04-leverkusen/4/bayer-04-leverkusen-die-aufstellung-gegen-vfb-stuttgart-ist-da-365875/")]
    [InlineData("/sc-freiburg/18/die-aufstellung-ist-da-400001/")]
    public void Lineup_news_is_recognised_by_its_address(string url)
    {
        Assert.True(LigaInsiderLineupNews.IsLineupNews(News(url, "Irgendein Titel")));
    }

    [Fact]
    public void Lineup_news_is_recognised_by_its_title()
    {
        Assert.True(LigaInsiderLineupNews.IsLineupNews(
            News("https://www.ligainsider.de/fc-st-pauli/20/neuigkeiten-vom-kiez-407062/", StPauliTitle)));
    }

    [Theory]
    [InlineData("https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/", "Beispiel kehrt zurück")]
    [InlineData("https://www.ligainsider.de/tsg-hoffenheim/10/voraussichtliche-aufstellung-der-tsg-hoffenheim-404800/", "Voraussichtliche Aufstellung der TSG")]
    [InlineData("https://www.ligainsider.de/tsg-hoffenheim/10/so-koennte-die-aufstellung-der-tsg-aussehen-404801/", "So könnte die Aufstellung aussehen")]
    [InlineData("https://www.ligainsider.de/ligainsider_1381/die-termine-in-der-uebersicht-499990/", "Die Termine in der Übersicht")]
    [InlineData("https://www.ligainsider.de/fc-bayern-muenchen/1/grundaufstellung-der-bayern-404802/", "Grundaufstellung der Bayern")]
    public void Other_news_is_not_a_lineup(string url, string title)
    {
        Assert.False(LigaInsiderLineupNews.IsLineupNews(News(url, title)));
    }

    [Theory]
    [InlineData("https://www.ligainsider.de/tsg-hoffenheim/10/aufstellung-der-tsg-hoffenheim-404807/", "Hoffenheim", "tsg-hoffenheim", "10")]
    [InlineData("https://www.ligainsider.de/1-fc-koeln/15/aufstellung-des-1-fc-koeln-408606/", "Köln", "1-fc-koeln", "15")]
    [InlineData("https://www.ligainsider.de/bayer-04-leverkusen/4/bayer-04-leverkusen-die-aufstellung-gegen-vfb-stuttgart-ist-da-365875/", "Leverkusen", "bayer-04-leverkusen", "4")]
    public void Club_comes_from_the_first_part_of_the_address(string url, string kickbaseTeamName, string slug, string id)
    {
        Assert.True(LigaInsiderLineupNews.TryGetClub(News(url, "Startelf"), out var teamName, out var teamPage));
        Assert.Equal(kickbaseTeamName, teamName);
        Assert.Equal((slug, id), teamPage);
    }

    [Theory]
    [InlineData("https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/")]
    [InlineData("https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/")]
    [InlineData("https://www.ligainsider.de/hamburger-sv/9/")]
    public void Unknown_club_or_player_news_has_no_club(string url)
    {
        Assert.False(LigaInsiderLineupNews.TryGetClub(News(url, StPauliTitle), out _, out _));
    }

    [Fact]
    public void Team_page_slug_maps_back_to_the_kickbase_team()
    {
        foreach (var teamPage in LigaInsiderTeamMap.TeamPages)
        {
            Assert.True(LigaInsiderTeamMap.TryGetByTeamPageSlug(teamPage.Slug, out var kickbaseTeamName, out var found));
            Assert.Equal(teamPage, found);
            Assert.True(LigaInsiderTeamMap.TryGetTeamPage(kickbaseTeamName, out var roundTrip));
            Assert.Equal(teamPage, roundTrip);
        }
    }
}
