using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderSetPieceParserTests
{
    // Aufbau wie in der Übersicht der Standardschützen vom Saisonstart 2026/27, Namen und Text erfunden.
    private const string Page = """
        <html><body><h3>Meistgelesen</h3><p>Elfmeter: Niemand</p>
        <div itemprop="articleBody">
          <p>Einleitung: wer schießt?</p>
        <h3>1. FC K&ouml;ln</h3><br>
        <p>Ecken- und Freistoßflanken: <b>Beispiel</b>, <b>M&uuml;ller</b>, Muster<br>
        Direkter Freistoß: <b>Beispiel</b>, Tester<br>
        Elfmeter: <b>Müller</b>, Muster</p>
        <p>Ecken gab es viele: Beispiel, Muster und andere.</p>
        <h3>SV Elversberg</h3><br>
        <p>Ecken- und Freistoßflanken: offen<br>
        Direkter Freistoß: Tester<br>
        Elfmeter: offen</p>
        <h3>So gefährlich waren die Vereine</h3>
        <p>Platz eins: alle.</p>
        </div></body></html>
        """;

    [Fact]
    public void Takers_AreReadPerTeamAndKind()
    {
        var list = LigaInsiderSetPieceParser.Parse(Page);

        Assert.Equal(2, list.TeamCount);
        Assert.Equal(
            [("Beispiel", true), ("Müller", true), ("Muster", false)],
            Of(list, "1. FC Köln", SetPieceKind.Corner));
        Assert.Equal([("Beispiel", true), ("Tester", false)], Of(list, "1. FC Köln", SetPieceKind.FreeKick));
        Assert.Equal([("Müller", true), ("Muster", false)], Of(list, "1. FC Köln", SetPieceKind.Penalty));
        Assert.Equal([new LigaInsiderSetPieceTaker("SV Elversberg", SetPieceKind.FreeKick, "Tester", false)], list.Takers.Where(taker => taker.TeamName == "SV Elversberg"));
    }

    [Fact]
    public void UnknownPage_HasNoTeams() =>
        Assert.Equal(0, LigaInsiderSetPieceParser.Parse("<html><body><h3>FC</h3><p>Elfmeter: Muster</p></body></html>").TeamCount);

    [Fact]
    public void Names_AreOnlySearchedInTheirTeam()
    {
        KickbasePlayerReference[] players =
        [
            new("k1", "Müller", "Köln"), new("e1", "Müller", "Elversberg"), new("k2", "Muster", "Köln"), new("k3", "Muster", "Köln"), new("x", "Müller", null),
        ];

        Assert.Equal("k1", LigaInsiderPlayerResolver.ResolveInTeam("Müller", "1. FC Köln", players));
        Assert.Equal("e1", LigaInsiderPlayerResolver.ResolveInTeam("Müller", "SV Elversberg", players));
        Assert.Null(LigaInsiderPlayerResolver.ResolveInTeam("Muster", "1. FC Köln", players));
    }

    private static IEnumerable<(string, bool)> Of(LigaInsiderSetPieceList list, string team, SetPieceKind kind) =>
        list.Takers.Where(taker => taker.TeamName == team && taker.Kind == kind).Select(taker => (taker.PlayerName, taker.IsMain));
}
