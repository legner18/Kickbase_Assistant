using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class TeamCrestUrlTests
{
    [Theory]
    [InlineData("content/file/abc123.png", "https://kickbase.b-cdn.net/content/file/abc123.png")]
    [InlineData("/content/file/abc123.png", "https://kickbase.b-cdn.net/content/file/abc123.png")]
    [InlineData("https://cdn.example.org/team/2.png", "https://cdn.example.org/team/2.png")]
    public void Builds_absolute_url(string raw, string expected) =>
        Assert.Equal(expected, TeamCrestUrl.From(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://insecure.example.org/2.png")]
    [InlineData("../secret.png")]
    [InlineData("content/file/a b.png")]
    public void Rejects_missing_or_odd_values(string? raw) =>
        Assert.Null(TeamCrestUrl.From(raw));
}
