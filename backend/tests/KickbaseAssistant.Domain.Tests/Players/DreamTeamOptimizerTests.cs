using System.Diagnostics;
using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class DreamTeamOptimizerTests
{
    private const long Mio = 1_000_000;

    private static DreamTeamCandidate Candidate(string id, int position, double millions, double points) =>
        new(id, position, (long)(millions * Mio), points);

    private static readonly Formation F442 = new(4, 4, 2);
    private static readonly Formation F343 = new(3, 4, 3);

    // Je Position ein teurer Star und mehrere günstigere Spieler.
    private static List<DreamTeamCandidate> BuildPool()
    {
        var pool = new List<DreamTeamCandidate>
        {
            Candidate("tw-star", 1, 30, 120),
            Candidate("tw-mid", 1, 8, 90),
            Candidate("tw-cheap", 1, 1, 40),
        };
        for (var i = 1; i <= 7; i++)
        {
            pool.Add(Candidate($"ab{i}", 2, 2 + i * 3, 50 + i * 10));
            pool.Add(Candidate($"mf{i}", 3, 3 + i * 3, 55 + i * 10));
            pool.Add(Candidate($"st{i}", 4, 4 + i * 4, 60 + i * 12));
        }

        return pool;
    }

    [Fact]
    public void FindBest_WithoutBudget_TakesTopPlayersOfEveryPosition()
    {
        var result = DreamTeamOptimizer.FindBest(BuildPool(), F442, budget: null);

        Assert.NotNull(result);
        Assert.Equal(11, result!.Players.Count);
        Assert.Single(result.Players, p => p.Position == 1);
        Assert.Equal(4, result.Players.Count(p => p.Position == 2));
        Assert.Equal(4, result.Players.Count(p => p.Position == 3));
        Assert.Equal(2, result.Players.Count(p => p.Position == 4));
        Assert.Contains(result.Players, p => p.PlayerId == "tw-star");
        Assert.Equal(new[] { "ab7", "ab6", "ab5", "ab4" }, result.Players.Where(p => p.Position == 2).Select(p => p.PlayerId));
        Assert.Equal(new[] { "st7", "st6" }, result.Players.Where(p => p.Position == 4).Select(p => p.PlayerId));
        Assert.Equal(result.Players.Sum(p => p.MarketValue), result.TotalMarketValue);
        Assert.Equal(result.Players.Sum(p => p.ExpectedPoints), result.TotalExpectedPoints, 6);
    }

    [Fact]
    public void FindBest_WithBudget_StaysWithinBudget_AndMatchesBruteForce()
    {
        var pool = BuildPool();
        var budget = 150 * Mio;

        var result = DreamTeamOptimizer.FindBest(pool, F442, budget);

        Assert.NotNull(result);
        Assert.True(result!.TotalMarketValue <= budget);
        Assert.Equal(BruteForceBest(pool, F442, budget), result.TotalExpectedPoints, 6);
    }

    [Fact]
    public void FindBest_GenerousBudget_SameAsUnlimited()
    {
        var pool = BuildPool();
        var unlimited = DreamTeamOptimizer.FindBest(pool, F442, null)!;

        var result = DreamTeamOptimizer.FindBest(pool, F442, unlimited.TotalMarketValue);

        Assert.NotNull(result);
        Assert.Equal(unlimited.Players.Select(p => p.PlayerId), result!.Players.Select(p => p.PlayerId));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void FindBest_RandomPools_MatchBruteForce(int seed)
    {
        var random = new Random(seed);
        var pool = new List<DreamTeamCandidate>();
        var sizes = new Dictionary<int, int> { [1] = 3, [2] = 5, [3] = 6, [4] = 5 };
        foreach (var (position, size) in sizes)
        {
            for (var i = 0; i < size; i++)
            {
                // Marktwert in 0,1-Mio.-Schritten, Punkte grob mit dem Preis verbunden.
                var value = random.Next(5, 300) * 100_000L;
                var points = Math.Round(value / (double)Mio * 4 + random.Next(0, 60), 1);
                pool.Add(new DreamTeamCandidate($"p{position}-{i}", position, value, points));
            }
        }

        foreach (var budgetMio in new[] { 40, 80, 120, 200 })
        {
            var budget = budgetMio * Mio;
            var expected = BruteForceBest(pool, F343, budget);
            var result = DreamTeamOptimizer.FindBest(pool, F343, budget);

            if (double.IsNegativeInfinity(expected))
            {
                Assert.Null(result);
                continue;
            }

            Assert.NotNull(result);
            Assert.True(result!.TotalMarketValue <= budget);
            Assert.Equal(expected, result.TotalExpectedPoints, 6);
        }
    }

    [Fact]
    public void FindBest_BudgetTooSmall_ReturnsNull()
    {
        Assert.Null(DreamTeamOptimizer.FindBest(BuildPool(), F442, 10 * Mio));
    }

    [Fact]
    public void FindBest_TooFewPlayersForPosition_ReturnsNull()
    {
        var pool = BuildPool().Where(p => p.Position != 4 || p.PlayerId == "st1").ToList();

        Assert.Null(DreamTeamOptimizer.FindBest(pool, F442, null));
    }

    [Fact]
    public void FindBest_EqualPoints_PrefersCheaperPlayer()
    {
        var pool = BuildPool();
        pool.Add(Candidate("tw-star-cheap", 1, 12, 120));

        var result = DreamTeamOptimizer.FindBest(pool, F442, 200 * Mio);

        Assert.NotNull(result);
        Assert.Contains(result!.Players, p => p.PlayerId == "tw-star-cheap");
        Assert.DoesNotContain(result.Players, p => p.PlayerId == "tw-star");
    }

    [Fact]
    public void FindBest_LargePool_IsFastAndWithinBudget()
    {
        var random = new Random(42);
        var pool = new List<DreamTeamCandidate>();
        var positions = new[] { 1, 2, 2, 2, 3, 3, 3, 4, 4 };
        for (var i = 0; i < 600; i++)
        {
            var value = random.Next(5, 600) * 100_000L + random.Next(0, 99_999);
            var points = value / (double)Mio * 3 + random.NextDouble() * 80;
            pool.Add(new DreamTeamCandidate($"p{i}", positions[i % positions.Length], value, points));
        }

        var stopwatch = Stopwatch.StartNew();
        foreach (var formation in LineupOptimizer.StandardFormations)
        {
            foreach (var budget in new long[] { 80 * Mio, 150 * Mio, 400 * Mio })
            {
                var result = DreamTeamOptimizer.FindBest(pool, formation, budget);
                Assert.NotNull(result);
                Assert.Equal(11, result!.Players.Count);
                Assert.True(result.TotalMarketValue <= budget);
                Assert.Equal(11, result.Players.Select(p => p.PlayerId).Distinct().Count());
            }
        }

        stopwatch.Stop();
        Assert.True(stopwatch.ElapsedMilliseconds < 5_000, $"{stopwatch.ElapsedMilliseconds} ms für {LineupOptimizer.StandardFormations.Count * 3} Läufe");
    }

    [Fact]
    public void FindBest_CoarseBudgetUnits_NeverExceedsBudget()
    {
        var random = new Random(7);
        var pool = new List<DreamTeamCandidate>();
        for (var i = 0; i < 200; i++)
        {
            var value = random.Next(1_000_000, 120_000_000);
            pool.Add(new DreamTeamCandidate($"p{i}", 1 + i % 4, value, value / (double)Mio + random.NextDouble() * 30));
        }

        // 700 Mio. → Einheit 350 Tsd., Preise werden aufgerundet.
        var budget = 700 * Mio;
        var unlimited = DreamTeamOptimizer.FindBest(pool, F442, null)!;
        Assert.True(unlimited.TotalMarketValue > budget, "Test braucht ein bindendes Budget");

        var result = DreamTeamOptimizer.FindBest(pool, F442, budget);

        Assert.NotNull(result);
        Assert.True(result!.TotalMarketValue <= budget);
        Assert.True(result.TotalExpectedPoints <= unlimited.TotalExpectedPoints + 1e-6);
    }

    [Theory]
    [InlineData("4-4-2", true)]
    [InlineData(" 3-5-2 ", true)]
    [InlineData("5-4-1", true)]
    [InlineData("4-2-4", true)]
    [InlineData("3-6-1", true)]
    [InlineData("5-2-3", true)]
    [InlineData("2-5-3", false)]
    [InlineData("4-4", false)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    public void TryParseFormation_OnlyStandardFormations(string? text, bool valid)
    {
        Assert.Equal(valid, DreamTeamOptimizer.TryParseFormation(text, out var formation));
        if (valid)
        {
            Assert.Equal(text!.Trim(), formation.ToString());
        }
    }

    [Fact]
    public void CurrentSeasonId_TakesHighestSeasonNumber()
    {
        Assert.Equal("2026", PlayerMatchdayPerformance.CurrentSeasonId(["2024", "2026", "2025", "2026"]));
        Assert.Equal("42", PlayerMatchdayPerformance.CurrentSeasonId(["9", "42"])); // als Zahl, nicht als Text
        Assert.Null(PlayerMatchdayPerformance.CurrentSeasonId([]));
    }

    private static double BruteForceBest(IReadOnlyList<DreamTeamCandidate> pool, Formation formation, long budget)
    {
        var best = double.NegativeInfinity;
        var requirements = DreamTeamOptimizer.Requirements(formation);
        var options = requirements
            .Select(r => Combinations(pool.Where(p => p.Position == r.Position).ToList(), r.Count).ToList())
            .ToList();

        void Search(int index, long cost, double points)
        {
            if (cost > budget)
            {
                return;
            }

            if (index == options.Count)
            {
                best = Math.Max(best, points);
                return;
            }

            foreach (var combination in options[index])
            {
                Search(index + 1, cost + combination.Sum(p => p.MarketValue), points + combination.Sum(p => p.ExpectedPoints));
            }
        }

        Search(0, 0, 0);
        return best;
    }

    private static IEnumerable<List<DreamTeamCandidate>> Combinations(List<DreamTeamCandidate> items, int count, int start = 0)
    {
        if (count == 0)
        {
            yield return [];
            yield break;
        }

        for (var i = start; i <= items.Count - count; i++)
        {
            foreach (var rest in Combinations(items, count - 1, i + 1))
            {
                rest.Insert(0, items[i]);
                yield return rest;
            }
        }
    }

    [Fact]
    public void FindBestFromSquad_PicksTheFormationWithTheMostPoints()
    {
        // Drei gute Stürmer, der vierte Verteidiger ist schwach: 3-4-3 statt 4-4-2.
        var squad = new List<DreamTeamCandidate> { Candidate("tw1", 1, 1, 50), Candidate("tw2", 1, 1, 80) };
        squad.AddRange(new[] { 90, 80, 70, 5 }.Select((points, i) => Candidate($"ab{i}", 2, 1, points)));
        squad.AddRange(new[] { 90, 80, 70, 60, 6 }.Select((points, i) => Candidate($"mf{i}", 3, 1, points)));
        squad.AddRange(new[] { 100, 90, 80 }.Select((points, i) => Candidate($"st{i}", 4, 1, points)));

        var lineup = DreamTeamOptimizer.FindBestFromSquad(squad);

        Assert.Equal(F343, lineup.Formation);
        Assert.Equal(["tw2", "ab0", "ab1", "ab2", "mf0", "mf1", "mf2", "mf3", "st0", "st1", "st2"], lineup.SlotPlayerIds);
    }

    [Fact]
    public void FindBestFromSquad_KeepsTheChosenFormation()
    {
        // 3-4-3 brächte mehr Punkte und wäre voll besetzt; für 5-3-2 fehlt ein Verteidiger.
        var squad = new List<DreamTeamCandidate> { Candidate("tw", 1, 1, 50) };
        squad.AddRange(new[] { 5, 90, 80, 70 }.Select((points, i) => Candidate($"ab{i}", 2, 1, points)));
        squad.AddRange(new[] { 60, 90, 80, 70 }.Select((points, i) => Candidate($"mf{i}", 3, 1, points)));
        squad.AddRange(new[] { 80, 100, 90 }.Select((points, i) => Candidate($"st{i}", 4, 1, points)));

        var lineup = DreamTeamOptimizer.FindBestFromSquad(squad, new Formation(5, 3, 2));

        Assert.Equal(new Formation(5, 3, 2), lineup.Formation);
        Assert.Equal(["tw", "ab1", "ab2", "ab3", "ab0", null, "mf1", "mf2", "mf3", "st1", "st2"], lineup.SlotPlayerIds);
    }

    [Fact]
    public void FindBestFromSquad_LeavesAsFewSlotsEmptyAsPossible()
    {
        // Nur zwei Verteidiger, dafür sechs im Mittelfeld: 3-6-1 besetzt mehr Plätze als jede andere Formation.
        var squad = new List<DreamTeamCandidate> { Candidate("st0", 4, 1, 10) };
        squad.AddRange(Enumerable.Range(0, 2).Select(i => Candidate($"ab{i}", 2, 1, 100 - i)));
        squad.AddRange(Enumerable.Range(0, 6).Select(i => Candidate($"mf{i}", 3, 1, 20 - i)));

        var lineup = DreamTeamOptimizer.FindBestFromSquad(squad);

        Assert.Equal(new Formation(3, 6, 1), lineup.Formation);
        Assert.Equal([null, "ab0", "ab1", null, "mf0", "mf1", "mf2", "mf3", "mf4", "mf5", "st0"], lineup.SlotPlayerIds);
        Assert.All(DreamTeamOptimizer.FindBestFromSquad([]).SlotPlayerIds, Assert.Null);
    }
}
