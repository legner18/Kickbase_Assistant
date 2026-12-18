using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Tests.Players;

public class LineupHistoryTests
{
    private sealed record Row(string Status, int? Chance, int Hour);

    [Fact]
    public void Consecutive_equal_entries_keep_the_oldest_of_each_run()
    {
        Row[] newestFirst =
        [
            new("Starting", 2, 30), new("Starting", 2, 20), new("Starting", 2, 10),
            new("Bench", 3, 9), new("Bench", 3, 5),
            new("Starting", 2, 4),
        ];

        var result = LineupHistory.CollapseRuns(newestFirst, row => (row.Status, row.Chance), 30);

        Assert.Equal([10, 5, 4], result.Select(row => row.Hour));
    }

    [Fact]
    public void Same_status_with_other_chance_is_a_change()
    {
        Row[] newestFirst = [new("Starting", 1, 3), new("Starting", 2, 2), new("Starting", null, 1)];

        var result = LineupHistory.CollapseRuns(newestFirst, row => (row.Status, row.Chance), 30);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void Result_is_limited_and_the_last_run_still_reaches_back()
    {
        Row[] newestFirst =
        [
            new("Starting", 1, 9), new("Bench", 4, 8), new("Bench", 4, 7), new("Out", 5, 6), new("Out", 5, 5),
        ];

        var result = LineupHistory.CollapseRuns(newestFirst, row => (row.Status, row.Chance), 2);

        Assert.Equal([9, 7], result.Select(row => row.Hour));
    }

    [Fact]
    public void Empty_history_stays_empty()
    {
        Assert.Empty(LineupHistory.CollapseRuns(Array.Empty<Row>(), row => row.Status, 30));
    }
}
