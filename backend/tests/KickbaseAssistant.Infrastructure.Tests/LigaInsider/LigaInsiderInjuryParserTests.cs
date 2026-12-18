using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderInjuryParserTests
{
    // Nachgebaut nach der echten Seite "Verletzte und gesperrte Spieler" vom 18.12.2026, Spielernamen
    // erfunden. Erster Block mit Wappen, zweiter ohne (Rückfall auf die Überschrift), dritter ohne Spieler.
    private const string Page = """
        <html><body>
        <nav><a href="/tsg-hoffenheim/10/"><img src="https://cdn.ligainsider.de/images/teams/small/tsg-1899-hoffenheim-wappen.png" alt="TSG Hoffenheim"></a></nav>
        <div class="personal_table personal_table_top">
          <div class="leg_table_title">
            <div class="left_table_icon"><img src="https://cdn.ligainsider.de/images/teams/medium/tsg-1899-hoffenheim-wappen.png" alt="TSG Hoffenheim"/></div>
            <h2 class="text-uppercase float-start">TSG Hoffenheim</h2>
            <div class="four_button_holder float-end"><!--a class="button_bayern" href="#">Zur Krankenakte Des Vereins</a--></div>
            <div class="clearfix"></div>
          </div>
          <div class="table_title table_title_top">
            <div class="small_table_column1 float-start"><strong>Spieler</strong></div>
            <div class="small_table_column2 float-start"><strong>Grund</strong></div>
          </div>
          <div class="small_table_holder">
            <div class="small_table_row">
              <div class="small_table_column1 float-start">
                <div class="left_icon float-start"><span><img src="https://cdn.ligainsider.de//images/icons/new/icon/rote-karte.png" alt="Rote Karte"/></span></div>
                <a href="/max-beispiel_100/"><div class="left_title"><strong>Max Beispiel</strong></div></a>
              </div>
              <div class="small_table_column2 float-start"><span></span></div>
              <div class="small_table_column4 float-end"><span></span></div>
            </div>
            <div class="small_table_row">
              <div class="small_table_column1 float-start">
                <div class="left_icon float-start"><span><img src="https://cdn.ligainsider.de//images/icons/new/icon/angeschlagen-down.png" alt="Schwerer angeschlagen "/></span></div>
                <a href="/jan-mueller-test_7/"><div class="left_title"><strong>Jan M&uuml;ller-Test</strong></div></a>
              </div>
              <div class="small_table_column2 float-start"><span>Muskelprobleme</span></div>
              <div class="small_table_column3 float-start"><span><a href="/jan-mueller-test_7/muskel-macht-zu-schaffen-500001/">Mus&shy;kel macht zu schaffen</a></span></div>
              <div class="small_table_column4 float-end"><span>2 Wochen </span></div>
            </div>
          </div>
        </div>
        <div class="personal_table personal_table_top">
          <div class="leg_table_title"><h2 class="text-uppercase float-start">1. FC Köln</h2></div>
          <div class="small_table_holder">
            <div class="small_table_row">
              <div class="small_table_column1 float-start">
                <div class="left_icon float-start"><span><img src="https://cdn.ligainsider.de//images/icons/new/icon/verletzung.png" alt="Verletzung"/></span></div>
                <a href="https://www.ligainsider.de/otto-ohnewappen_55/"><div class="left_title"><strong>Otto Ohnewappen</strong></div></a>
              </div>
            </div>
          </div>
        </div>
        <div class="personal_table personal_table_top">
          <div class="leg_table_title">
            <div class="left_table_icon"><img src="https://cdn.ligainsider.de/images/teams/medium/sv-07-elversberg-wappen.png" alt="SV 07 Elversberg"/></div>
            <h2 class="text-uppercase float-start">SV 07 Elversberg</h2>
          </div>
          <div class="small_table_holder">
            <div class="small_table_row">
              <div class="small_table_column_noentry float-start text-center"><span>Derzeit keine verletzten oder gesperrten Spieler</span></div>
            </div>
          </div>
        </div>
        </body></html>
        """;

    [Fact]
    public void Each_team_block_yields_its_players()
    {
        var list = LigaInsiderInjuryParser.Parse(Page);

        Assert.Equal(3, list.TeamCount);
        Assert.Equal(["Max Beispiel", "Jan Müller-Test", "Otto Ohnewappen"], list.Injuries.Select(injury => injury.PlayerName));
    }

    [Fact]
    public void Team_comes_from_the_crest_and_reason_from_the_icon()
    {
        var injury = LigaInsiderInjuryParser.Parse(Page).Injuries[0];

        Assert.Equal(new LigaInsiderInjury("tsg-1899-hoffenheim", "TSG Hoffenheim", "Max Beispiel", "max-beispiel", "Rote Karte"), injury);
    }

    [Fact]
    public void Player_link_is_used_not_the_news_link_and_reason_is_trimmed()
    {
        var injury = LigaInsiderInjuryParser.Parse(Page).Injuries[1];

        Assert.Equal("jan-mueller-test", injury.PlayerSlug);
        Assert.Equal("Schwerer angeschlagen", injury.Reason);
    }

    [Fact]
    public void Team_without_crest_falls_back_to_the_heading()
    {
        var injury = LigaInsiderInjuryParser.Parse(Page).Injuries[2];

        Assert.Equal("1-fc-koeln", injury.TeamSlug);
        Assert.Equal("1. FC Köln", injury.TeamName);
        Assert.Equal("otto-ohnewappen", injury.PlayerSlug);
        Assert.Equal("Verletzung", injury.Reason);
    }

    [Fact]
    public void Page_without_team_blocks_returns_nothing()
    {
        var list = LigaInsiderInjuryParser.Parse("<html><body><h1>Wartungsarbeiten</h1></body></html>");

        Assert.Equal(0, list.TeamCount);
        Assert.Empty(list.Injuries);
    }
}
