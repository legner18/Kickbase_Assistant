using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class FixtureDifficultyCalculatorTests
{
    // 5 Teams, Platz 1 (A) = stärkster Gegner, Platz 5 (E) = schwächster.
    private static readonly Dictionary<string, int> Placements = new()
    {
        ["A"] = 1,
        ["B"] = 2,
        ["C"] = 3,
        ["D"] = 4,
        ["E"] = 5,
    };

    /// <summary>Spieltag 1 am 2. Januar um 15:30 Uhr, dann jede Woche einer.</summary>
    private static DateTimeOffset Kickoff(int day) => new(2027, 1, 2 + ((day - 1) * 7), 15, 30, 0, TimeSpan.FromHours(1));

    private static DateTimeOffset BeforeDay(int day) => Kickoff(day).AddMinutes(-1);

    private static FixtureMatch Match(int day, string home, string away) => new(day, Kickoff(day), home, away);

    [Fact]
    public void ComputeUpcomingFixtures_OrdersByDayAndRespectsLookahead()
    {
        var matches = new[]
        {
            Match(2, "X", "B"),
            Match(1, "X", "A"),
            Match(3, "C", "X"),
        };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(1), Placements, lookahead: 2);

        Assert.Equal(2, fixtures.Count);
        Assert.Equal(1, fixtures[0].Day);
        Assert.Equal("A", fixtures[0].OpponentTeamId);
        Assert.Equal(2, fixtures[1].Day);
        Assert.Equal("B", fixtures[1].OpponentTeamId);
    }

    [Fact]
    public void ComputeUpcomingFixtures_SetsIsHomeCorrectly()
    {
        var matches = new[]
        {
            Match(1, "X", "A"), // X spielt zuhause
            Match(2, "C", "X"), // X spielt auswärts
        };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(1), Placements);

        Assert.True(fixtures[0].IsHome);
        Assert.False(fixtures[1].IsHome);
    }

    [Fact]
    public void ComputeUpcomingFixtures_TopPlacedOpponent_IsHardestTier()
    {
        var matches = new[] { Match(1, "X", "A") };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(1), Placements);

        Assert.Equal(5, fixtures[0].DifficultyTier);
    }

    [Fact]
    public void ComputeUpcomingFixtures_BottomPlacedOpponent_IsEasiestTier()
    {
        var matches = new[] { Match(1, "X", "E") };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(1), Placements);

        Assert.Equal(1, fixtures[0].DifficultyTier);
    }

    [Fact]
    public void RunningMatchday_CountsForTeamsThatStillHaveToPlay()
    {
        // Samstagabend an Spieltag 1: X hat gespielt, Y ist erst am Sonntag dran.
        var matches = new[]
        {
            Match(1, "X", "A"),
            new FixtureMatch(1, Kickoff(1).AddDays(1), "Y", "A"),
            Match(2, "X", "E"),
            Match(2, "Y", "E"),
        };
        var saturdayEvening = Kickoff(1).AddHours(4);

        Assert.Equal(["E"], Opponents("X"));
        Assert.Equal(["A", "E"], Opponents("Y"));
        Assert.Equal(100, FixtureDifficultyCalculator.ComputeScore("X", matches, saturdayEvening, Placements));
        Assert.Equal(60, FixtureDifficultyCalculator.ComputeScore("Y", matches, saturdayEvening, Placements));

        IEnumerable<string> Opponents(string team) => FixtureDifficultyCalculator
            .ComputeUpcomingFixtures(team, matches, saturdayEvening, Placements).Select(fixture => fixture.OpponentTeamId);
    }

    [Fact]
    public void PostponedMatch_CountsAtItsNewDate()
    {
        var matches = new[]
        {
            new FixtureMatch(1, Kickoff(3).AddDays(-3), "X", "A"), // verlegt auf Mittwoch vor Spieltag 3
            Match(2, "X", "B"),
            Match(3, "X", "C"),
        };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(2), Placements);

        Assert.Equal([2, 1, 3], fixtures.Select(fixture => fixture.Day));
    }

    [Fact]
    public void ComputeUpcomingFixtures_IgnoresPastMatchdays()
    {
        var matches = new[]
        {
            Match(1, "X", "A"),
            Match(2, "X", "B"),
        };

        var fixtures = FixtureDifficultyCalculator.ComputeUpcomingFixtures("X", matches, BeforeDay(2), Placements);

        Assert.Single(fixtures);
        Assert.Equal("B", fixtures[0].OpponentTeamId);
    }

    [Fact]
    public void ComputeScore_NoUpcomingMatches_ReturnsNeutral50()
    {
        var score = FixtureDifficultyCalculator.ComputeScore("X", [], BeforeDay(1), Placements);

        Assert.Equal(50, score);
    }

    [Fact]
    public void ComputeScore_ToughestOpponent_IsLowScore()
    {
        var matches = new[] { Match(1, "X", "A") };

        var score = FixtureDifficultyCalculator.ComputeScore("X", matches, BeforeDay(1), Placements);

        // Platz 1 von 5 Teams -> 1/5 * 100 = 20
        Assert.Equal(20, score, precision: 0);
    }
}
