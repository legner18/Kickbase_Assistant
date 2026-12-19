using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Players;

namespace KickbaseAssistant.Infrastructure.Tests.Players;

public class PlayerPerformanceTests
{
    [Fact]
    public void DoubledMatchday_KeepsTheOneHePlayed()
    {
        var performance = PlayerPerformance.From([Season("34", "2025/2026", (19, 12, "15'"), (20, null, null), (20, 85, "90'"), (21, 40, "64'"), (21, null, null))]);

        Assert.Equal([new(19, 12, 15), new(20, 85, 90), new(21, 40, 64)], performance.Current!.Matchdays);
        Assert.Equal(2, performance.DoubledMatchdays);
    }

    [Fact]
    public void DoubledMatchday_WithTwoAppearances_KeepsTheLongerOne()
    {
        // Beide Vereine geben denselben Spieltag an, weil ein Spiel nachgeholt wurde.
        var performance = PlayerPerformance.From(
            [Season("34", "2025/2026", (20, 90, "20'")), Season("34", "2025/2026", (20, 30, "90'"), (21, 7, "5'"))]);

        Assert.Equal([new(20, 30, 90), new(21, 7, 5)], performance.Current!.Matchdays);
        Assert.Empty(performance.Earlier);
        Assert.Equal(1, performance.DoubledMatchdays);
    }

    /// <summary>Wie bei einem Spieler, der nach dem ersten Zweitliga-Spieltag in die Bundesliga ging (42).</summary>
    [Fact]
    public void SeasonOfAnotherCompetition_IsNotTheCurrentOne_EvenWithAHigherNumber()
    {
        var performance = PlayerPerformance.From([
            Season("34", "2025/2026", (1, 10, "90'"), (34, 20, "90'")),
            Season("43", "2026/2027", (1, null, null)),
            Season("42", "2026/2027", (1, 50, "90'"), (34, null, null)),
        ]);

        Assert.Equal("42", performance.Current!.Id);
        Assert.Equal(["43"], performance.ParallelSeasonIds);
        Assert.Equal(["34"], performance.Earlier.Select(season => season.Id));
        Assert.True(performance.Current.HasPlayed(1));
        Assert.False(performance.Current.HasPlayed(34)); // kommt erst noch
        Assert.False(performance.Current.HasPlayed(2));
    }

    [Fact]
    public void WithoutReadableLabels_TakesTheHighestNumber_AndDropsNothing()
    {
        var performance = PlayerPerformance.From([Season("9", "", (34, 1, "90'")), Season("42", "?", (34, 2, "90'")), Season("34", "neu", (34, 3, "90'"))]);

        Assert.Equal("42", performance.Current!.Id);
        Assert.Equal(["34", "9"], performance.Earlier.Select(season => season.Id).Order());
        Assert.Empty(performance.ParallelSeasonIds);
    }

    [Fact]
    public void MissingValues_MeanNotPlayed_AndMatchdaysWithoutNumberAreSkipped()
    {
        var performance = PlayerPerformance.From([Season("42", "2026/2027", (2, -12, "59'"), (1, 3, "60'"), (3, null, "abc"), (0, 50, "90'"), (0, 60, "90'"))]);

        Assert.Equal([new(1, 3, 60), new(2, -12, 59), new(3, 0, 0)], performance.Current!.Matchdays);
        Assert.Equal([true, false, false], performance.Current.Matchdays.Select(matchday => matchday.StartedInLineup));
        Assert.Equal(0, performance.DoubledMatchdays);
        Assert.Null(PlayerPerformance.From([]).Current);
    }

    private static KickbasePlayerPerformanceSeasonDto Season(string id, string label, params (int Day, int? Points, string? Minutes)[] matchdays) => new()
    {
        SeasonId = id,
        SeasonLabel = label,
        Matchdays = [.. matchdays.Select(m => new KickbasePlayerPerformanceMatchdayDto { Day = m.Day, Points = m.Points, MinutesPlayedRaw = m.Minutes })],
    };
}
