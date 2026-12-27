using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Leagues;

public class LiveProjectionCalculatorTests
{
    private static readonly DateTimeOffset Kickoff = new(2026, 12, 12, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ProjectPlayer_FinishedMatch_KeepsFinalPoints()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Finished, 90, 154, 100, null));

        Assert.Equal(LivePlayerState.Finished, result.State);
        Assert.Equal(154, result.Points);
        Assert.Equal(0, result.ExpectedRemaining);
        Assert.Equal(154, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_RunningMatch_AddsAveragePerMinuteForRemainingMinutes()
    {
        // 60 Minuten gespielt, 30 übrig: 90 Ø-Punkte / 90 × 30 = 30.
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, 60, 40, 90, null));

        Assert.Equal(LivePlayerState.Running, result.State);
        Assert.Equal(40, result.Points);
        Assert.Equal(30, result.ExpectedRemaining, 6);
        Assert.Equal(70, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_LeftPitch_KeepsPointsWithoutRemaining()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, 60, 80, 120, 1.0, LeftPitch: true));

        Assert.Equal(LivePlayerState.Running, result.State);
        Assert.Equal(0, result.ExpectedRemaining);
        Assert.Equal(80, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_RunningMatch_RemainingNeverExceedsOneAverageMatch()
    {
        var beforeKickoff = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, -5, 0, 90, null));
        var overtime = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, 120, 10, 90, null));

        Assert.Equal(90, beforeKickoff.ExpectedRemaining, 6);
        Assert.Equal(0, overtime.ExpectedRemaining, 6);
    }

    [Fact]
    public void ProjectPlayer_RunningMatchWithoutLivePoints_IsNotPlaying()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, 30, null, 120, 1.0));

        Assert.Equal(LivePlayerState.NotPlaying, result.State);
        Assert.Equal(0, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_FinishedMatchWithoutLivePoints_IsNotPlaying()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Finished, 90, null, 120, 1.0));

        Assert.Equal(LivePlayerState.NotPlaying, result.State);
        Assert.Equal(0, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_NotStarted_UsesAverageTimesStartProbability()
    {
        var doubtful = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.NotStarted, 0, null, 100, 0.5));
        var unknown = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.NotStarted, 0, null, 100, null));

        Assert.Equal(LivePlayerState.NotStarted, doubtful.State);
        Assert.Equal(50, doubtful.ProjectedPoints);
        Assert.Equal(100, unknown.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_NotStartedInjuredWithoutLineupInfo_ExpectsNothing()
    {
        var injured = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.NotStarted, 0, null, 100, null, Injured: true));
        var injuredButStarting = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.NotStarted, 0, null, 100, 1.0, Injured: true));

        Assert.Equal(0, injured.ProjectedPoints);
        Assert.Equal(100, injuredButStarting.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_NegativeAverage_ExpectsNoNegativeRemainingPoints()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(LiveMatchStatus.Live, 45, -20, -30, null));

        Assert.Equal(0, result.ExpectedRemaining);
        Assert.Equal(-20, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectPlayer_NoMatch_IsZero()
    {
        var result = LiveProjectionCalculator.ProjectPlayer(new(null, 0, null, 100, 1.0));

        Assert.Equal(LivePlayerState.NoMatch, result.State);
        Assert.Equal(0, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectManager_SumsCurrentAndProjectedPoints()
    {
        var lineup = new[]
        {
            new LivePlayerProjection(LivePlayerState.Finished, 100, 0),
            new LivePlayerProjection(LivePlayerState.Running, 40, 30.4),
            new LivePlayerProjection(LivePlayerState.NotStarted, 0, 80.6),
        };

        var result = LiveProjectionCalculator.ProjectManager(lineup, pointsCounted: true, kickbasePoints: 999);

        Assert.Equal(140, result.Points);
        Assert.Equal(100 + 70 + 81, result.ProjectedPoints);
    }

    [Fact]
    public void ProjectManager_PointsNotCounted_UsesKickbasePointsWithoutProjection()
    {
        var lineup = new[] { new LivePlayerProjection(LivePlayerState.NotStarted, 0, 80) };

        var result = LiveProjectionCalculator.ProjectManager(lineup, pointsCounted: false, kickbasePoints: 12);

        Assert.Equal(12, result.Points);
        Assert.Equal(12, result.ProjectedPoints);
    }

    [Theory]
    [InlineData("67", 67)]
    [InlineData("45+2", 45)]
    [InlineData(" 12' ", 12)]
    [InlineData("95", 90)]
    public void PlayedMinutes_ParsesKickbaseMinute(string minute, int expected)
    {
        Assert.Equal(expected, LiveProjectionCalculator.PlayedMinutes(minute, Kickoff, Kickoff.AddHours(5)));
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(20, 20)]
    [InlineData(55, 45)]
    [InlineData(80, 65)]
    [InlineData(200, 90)]
    public void PlayedMinutes_WithoutMinute_EstimatesFromKickoff(int minutesSinceKickoff, int expected)
    {
        Assert.Equal(expected, LiveProjectionCalculator.PlayedMinutes(null, Kickoff, Kickoff.AddMinutes(minutesSinceKickoff)));
        Assert.Equal(expected, LiveProjectionCalculator.PlayedMinutes("HZ", Kickoff, Kickoff.AddMinutes(minutesSinceKickoff)));
    }

    [Fact]
    public void Ranks_SharesPlacesForEqualValues()
    {
        Assert.Equal([1, 2, 2, 4], LiveProjectionCalculator.Ranks([300, 200, 200, 100]));
        Assert.Equal([3, 1, 2], LiveProjectionCalculator.Ranks([10, 30, 20]));
    }
}
