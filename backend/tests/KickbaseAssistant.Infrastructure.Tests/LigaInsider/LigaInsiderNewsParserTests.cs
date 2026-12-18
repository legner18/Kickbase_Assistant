using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderNewsParserTests
{
    // Nachgebaut nach dem Aufbau der echten Übersicht vom 16.12.2026: Links und Bildpfade wie dort,
    // Namen und Überschriften erfunden.
    private const string Page = """
        <nav><a href="/bundesliga/transfers/">Transfers</a><img src="https://cdn.ligainsider.de/images/teams/small/fc-augsburg-wappen.png" alt="FC Augsburg"></nav>
        <div class="top"><a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/">Beispiel kehrt zurück</a></div>
        <article>
          <a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/"><img src="https://cdn.ligainsider.de/images/player/team/minor/max-beispiel.jpg" alt="Max Beispiel"></a>
          <a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/"><img src="https://cdn.ligainsider.de/images/teams/small/rb-leipzig-wappen.png" alt="RB Leipzig"></a>
          <a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/">Beispiel kehrt zu&shy;rück</a>
          <a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/">Der Stürmer stand am Mittwoch wieder auf dem Platz und trainierte mit.</a>
          <img src="https://cdn.ligainsider.de//images/icons/new/small/fit.png" alt="Fit">
          <a href="https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/#comments">12 Kommentare</a>
        </article>
        <article>
          <a href="/jan-mueller-test_7/klub-will-mueller-test-halten-ndash-ausgang-offen-500001/"><img data-src="https://cdn.ligainsider.de/images/player/team/minor/jan.jpg" alt="Jan Müller-Test"></a>
          <a href="/jan-mueller-test_7/klub-will-mueller-test-halten-ndash-ausgang-offen-500001/"><img src="https://cdn.ligainsider.de/images/teams/small/borussia-dortmund-wappen.png" alt="Borussia Dortmund"></a>
          <a href="/jan-mueller-test_7/klub-will-mueller-test-halten-ndash-ausgang-offen-500001/">
             Klub will Müller-Test halten &ndash; Ausgang offen
          </a>
          <img src="https://cdn.ligainsider.de//images/icons/new/small/angeschlagen-unsure.png" alt="Angeschlagen">
        </article>
        <article>
          <a href="/ligainsider_1381/die-termine-in-der-uebersicht-499990/"><img src="https://cdn.ligainsider.de/images/player/team/minor/li.jpg" alt="LigaInsider"></a>
          <a href="/ligainsider_1381/die-termine-in-der-uebersicht-499990/">Weiterlesen</a>
        </article>
        <footer><a href="/impressum/">Impressum</a><img src="/images/icons/app.png" alt="App laden"></footer>
        """;

    [Fact]
    public void Parse_Overview_ReturnsEachNewsOnce()
    {
        var news = LigaInsiderNewsParser.Parse(Page);

        Assert.Equal([500002L, 500001L, 499990L], news.Select(item => item.Id));
    }

    [Fact]
    public void Parse_FullEntry_ReadsAllFields()
    {
        var item = LigaInsiderNewsParser.Parse(Page)[0];

        Assert.Equal("Beispiel kehrt zurück", item.Title);
        Assert.Equal("https://www.ligainsider.de/max-beispiel_100/beispiel-kehrt-zurueck-500002/", item.Url);
        Assert.Equal("Max Beispiel", item.PlayerName);
        Assert.Equal("RB Leipzig", item.TeamName);
        Assert.Equal("rb-leipzig", item.TeamSlug);
        Assert.Equal("Fit", item.Category);
    }

    [Fact]
    public void Parse_RelativeLinksAndLazyImages_AreSupported()
    {
        var item = LigaInsiderNewsParser.Parse(Page)[1];

        Assert.Equal("Klub will Müller-Test halten – Ausgang offen", item.Title);
        Assert.Equal("https://www.ligainsider.de/jan-mueller-test_7/klub-will-mueller-test-halten-ndash-ausgang-offen-500001/", item.Url);
        Assert.Equal("Jan Müller-Test", item.PlayerName);
        Assert.Equal("Angeschlagen", item.Category);
    }

    [Fact]
    public void Parse_EditorialNewsWithoutUsableTitle_FallsBackToSlugAndHasNoPlayer()
    {
        var item = LigaInsiderNewsParser.Parse(Page)[2];

        Assert.Equal("Die Termine In Der Uebersicht", item.Title);
        Assert.Null(item.PlayerName);
        Assert.Null(item.Category);
    }

    [Fact]
    public void Parse_PageWithoutNews_ReturnsEmptyList()
    {
        Assert.Empty(LigaInsiderNewsParser.Parse("<html><body><a href=\"/impressum/\">Impressum</a></body></html>"));
    }

    // Vereins-News nach den Adressen, die LigaInsider für die offizielle Aufstellung nutzt; der
    // Aufbau drumherum wie bei den Spieler-News oben.
    private const string TeamNewsPage = """
        <nav><a href="/fc-st-pauli/20/">FC St. Pauli</a><a href="/fc-bayern-muenchen/1/spielplan-2026/">Spielplan</a></nav>
        <article>
          <a href="https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/"><img src="https://cdn.ligainsider.de/images/teams/small/fc-st-pauli-wappen.png" alt="FC St. Pauli"></a>
          <a href="https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/">Startelf: Vasilj &ndash; Dźwigała, Wahl, Mets &ndash; Pyrka, Fujita, Smith, Sands, Ritzka &ndash; Jones, Pereira Lage</a>
          <a href="https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/#comments">3 Kommentare</a>
        </article>
        <article>
          <a href="/tsg-hoffenheim/10/aufstellung-der-tsg-hoffenheim-404807/"><img src="https://cdn.ligainsider.de/images/teams/small/vfb-stuttgart-wappen.png" alt="VfB Stuttgart"></a>
          <a href="/tsg-hoffenheim/10/aufstellung-der-tsg-hoffenheim-404807/">Aufstellung der TSG Hoffenheim</a>
        </article>
        """;

    [Fact]
    public void Parse_TeamNews_KeepsTheStartingElevenAsTitle()
    {
        var item = Assert.Single(LigaInsiderNewsParser.Parse(TeamNewsPage), news => news.Id == 407062);

        Assert.Equal(
            "Startelf: Vasilj – Dźwigała, Wahl, Mets – Pyrka, Fujita, Smith, Sands, Ritzka – Jones, Pereira Lage", item.Title);
        Assert.Equal("https://www.ligainsider.de/fc-st-pauli/20/aufstellung-vom-fc-st-pauli-407062/", item.Url);
        Assert.Null(item.PlayerName);
        Assert.Equal("fc-st-pauli", item.TeamSlug);
        Assert.Equal("FC St. Pauli", item.TeamName);
    }

    [Fact]
    public void Parse_TeamNewsWithoutStartingEleven_UsesTitleMatchingTheSlug_AndIgnoresOtherCrests()
    {
        var item = Assert.Single(LigaInsiderNewsParser.Parse(TeamNewsPage), news => news.Id == 404807);

        Assert.Equal("Aufstellung der TSG Hoffenheim", item.Title);
        Assert.Equal("tsg-hoffenheim", item.TeamSlug);
        Assert.Null(item.TeamName);
        Assert.Null(item.PlayerName);
    }

    [Fact]
    public void Parse_TeamPagesWithoutNewsId_AreNoNews()
    {
        Assert.Equal([407062L, 404807L], LigaInsiderNewsParser.Parse(TeamNewsPage).Select(news => news.Id));
    }

    [Fact]
    public void IsClubNews_OnlyForTeamNews()
    {
        // Vereins-News gehen nur an die offizielle Startelf, Spieler- und Redaktions-News in die Liste.
        Assert.All(LigaInsiderNewsParser.Parse(TeamNewsPage), news => Assert.True(news.IsClubNews));
        Assert.All(LigaInsiderNewsParser.Parse(Page), news => Assert.False(news.IsClubNews));
    }
}
