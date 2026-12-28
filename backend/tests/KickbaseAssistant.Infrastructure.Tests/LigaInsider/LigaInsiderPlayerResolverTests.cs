using KickbaseAssistant.Infrastructure.LigaInsider;

namespace KickbaseAssistant.Infrastructure.Tests.LigaInsider;

public class LigaInsiderPlayerResolverTests
{
    private static readonly KickbasePlayerReference[] Players =
    [
        new("1", "Müller", "Bayern"),
        new("2", "Müller", "Mainz"),
        new("3", "Lukeba", "Leipzig"),
        new("4", "Jonas Hofmann", "Leverkusen"),
        new("5", "Hofmann", "Leverkusen"),
    ];

    [Theory]
    [InlineData("Castello Lukeba", "rb-leipzig", "3")]
    [InlineData("Florian Müller", "1-fsv-mainz-05", "2")]
    [InlineData("Jonas Hofmann", "bayer-04-leverkusen", "4")]
    [InlineData("Castello Lukeba", null, "3")]
    [InlineData("Castello Lukeba", "unbekannter-verein", "3")]
    public void Resolve_UniquePlayer_ReturnsId(string playerName, string? teamSlug, string expectedId)
    {
        Assert.Equal(expectedId, LigaInsiderPlayerResolver.Resolve(CreateNews(playerName, teamSlug), Players));
    }

    [Theory]
    [InlineData("Thomas Müller", null)]
    [InlineData("Castello Lukeba", "fc-bayern-muenchen")]
    [InlineData("Niemand Bekanntes", "rb-leipzig")]
    [InlineData(null, null)]
    public void Resolve_AmbiguousOrUnknownPlayer_ReturnsNull(string? playerName, string? teamSlug)
    {
        Assert.Null(LigaInsiderPlayerResolver.Resolve(CreateNews(playerName, teamSlug), Players));
    }

    [Theory]
    [InlineData("Timo Becker", "2")]
    [InlineData("Becker", null)]
    [InlineData("Sheraldo Becker", null)]
    public void Resolve_SameLastName_NeedsTheFirstName(string playerName, string? expectedId)
    {
        KickbasePlayerReference[] players = [new("1", "Becker", "Schalke"), new("2", "Becker", "Schalke", "Timo")];

        Assert.Equal(expectedId, LigaInsiderPlayerResolver.ResolveInTeam(playerName, "FC Schalke 04", players));
    }

    private static LigaInsiderNews CreateNews(string? playerName, string? teamSlug) =>
        new(1, "Titel", "https://www.ligainsider.de/x_1/titel-1/", playerName, null, teamSlug, null);
}
