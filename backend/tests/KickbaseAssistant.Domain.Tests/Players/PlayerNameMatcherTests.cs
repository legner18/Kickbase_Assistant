using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class PlayerNameMatcherTests
{
    [Theory]
    [InlineData("Lukeba", "Castello Lukeba")]
    [InlineData("Kim", "Min-jae Kim")]
    [InlineData("Min-Jae Kim", "Kim Min-jae")]
    [InlineData("K. Adeyemi", "Karim Adeyemi")]
    [InlineData("Højlund", "Rasmus Hojlund")]
    [InlineData("Müller", "Thomas Müller")]
    [InlineData("O'Riley", "Matt O’Riley")]
    public void Matches_SamePlayerInDifferentSpelling_ReturnsTrue(string kickbaseName, string fullName)
    {
        Assert.True(PlayerNameMatcher.Matches(kickbaseName, fullName));
    }

    [Theory]
    [InlineData("Can", "Duncan Smith")]
    [InlineData("N. Schlotterbeck", "Keven Schlotterbeck")]
    [InlineData("K.", "Karim Adeyemi")]
    [InlineData("", "Karim Adeyemi")]
    public void Matches_DifferentPlayer_ReturnsFalse(string kickbaseName, string fullName)
    {
        Assert.False(PlayerNameMatcher.Matches(kickbaseName, fullName));
    }
}
