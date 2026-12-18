using KickbaseAssistant.Domain.Market;

namespace KickbaseAssistant.Domain.Tests.Market;

public class TransferParticipantsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);

    private static TransferActivity Transfer(string? buyer, string? seller, string playerId = "p1") =>
        new(playerId, "Leo Mitte", Now, 9_300_000, buyer, seller);

    [Fact]
    public void Names_BuyersAndSellersOnce_WithoutKickbase()
    {
        var names = TransferParticipants.Names(
        [
            Transfer("Anna", null),           // Kauf vom Markt (Kickbase verkauft)
            Transfer(null, "Ben", "p2"),      // Verkauf an Kickbase
            Transfer("anna ", "Carla", "p3"), // Anna noch einmal, anders geschrieben
            Transfer("", "  ", "p4"),
        ]);

        Assert.Equal(["Anna", "Ben", "Carla"], names);
    }

    [Fact]
    public void Match_IgnoresCaseAndSpaces()
    {
        var match = TransferParticipants.Match(
            ["anna", "Ben"],
            [new LeagueManagerRef("u1", " Anna"), new LeagueManagerRef("u2", "BEN"), new LeagueManagerRef("u3", "Carla")]);

        Assert.Equal(["u1", "u2"], match.Managers.Select(manager => manager.Id));
        Assert.Empty(match.Unresolved);
    }

    [Fact]
    public void Match_SameManagerFromSeveralSources_Once()
    {
        // Derselbe Manager kommt aus App-Benutzern, Liga-Analyse und Kader, einmal mit altem Namen.
        var match = TransferParticipants.Match(
            ["Anna", "Anna B."],
            [new LeagueManagerRef("u1", "Anna"), new LeagueManagerRef("u1", "Anna"), new LeagueManagerRef("u1", "Anna B.")]);

        Assert.Equal(["u1"], match.Managers.Select(manager => manager.Id));
    }

    [Fact]
    public void Match_TwoManagersWithSameName_Both()
    {
        var match = TransferParticipants.Match(["Max"], [new LeagueManagerRef("u1", "Max"), new LeagueManagerRef("u2", "max")]);

        Assert.Equal(["u1", "u2"], match.Managers.Select(manager => manager.Id));
    }

    [Fact]
    public void Match_UnknownName_Unresolved()
    {
        var match = TransferParticipants.Match(
            ["Anna", "Neu"],
            [new LeagueManagerRef("u1", "Anna"), new LeagueManagerRef("", "Neu"), new LeagueManagerRef("u9", "")]);

        Assert.Equal(["u1"], match.Managers.Select(manager => manager.Id));
        Assert.Equal(["Neu"], match.Unresolved);
    }
}
