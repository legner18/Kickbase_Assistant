using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class SellPlanOptimizerTests
{
    // 13 Spieler, beste Elf im 3-4-3 mit 620 Punkten: tw1, ab1-3, mf1-4, st1-3. Auf der Bank tw2 und
    // ab4 - geht einer der Elf, springt einer von beiden ein, notfalls in einer anderen Formation.
    private static List<SellCandidate> BuildSquad() =>
    [
        Player("tw1", 1, 2_000_000, 50),
        Player("tw2", 1, 1_500_000, 45),
        Player("ab1", 2, 3_000_000, 60),
        Player("ab2", 2, 3_000_000, 55),
        Player("ab3", 2, 3_000_000, 45),
        Player("ab4", 2, 2_000_000, 30),
        Player("mf1", 3, 4_000_000, 70),
        Player("mf2", 3, 4_000_000, 65),
        Player("mf3", 3, 4_000_000, 50),
        Player("mf4", 3, 4_000_000, 40),
        Player("st1", 4, 5_000_000, 80),
        Player("st2", 4, 5_000_000, 60),
        Player("st3", 4, 5_000_000, 45),
    ];

    private static SellCandidate Player(string id, int position, int marketValue, double points, double startProbability = 1, bool locked = false) =>
        new(id, id.ToUpperInvariant(), position, marketValue, points, startProbability, locked);

    private static IReadOnlyList<SellCombination> Find(IReadOnlyList<SellCandidate> squad, double balance, int maxResults = 3) =>
        SellPlanOptimizer.FindBestCombinations(squad, balance, targetBalance: 0, maxResults);

    [Fact]
    public void FindBestCombinations_AlreadyAboveTarget_OnlySuggestsKeepingEveryone()
    {
        var squad = BuildSquad();
        squad.Add(Player("minus", 2, 500_000, -12)); // ein Verkauf ohne Not, auch wenn er zuletzt Minuspunkte holte

        var result = Assert.Single(Find(squad, balance: 1_000_000));

        Assert.Empty(result.PlayerIds);
        Assert.Equal((0, 14, 0), (result.LostExpectedPoints, result.RemainingSquadSize, result.OpenSlots));
    }

    [Fact]
    public void FindBestCombinations_NegativeBalance_OnlyReturnsCombinationsMeetingTarget()
    {
        var results = Find(BuildSquad(), balance: -1_500_000);

        Assert.Equal(3, results.Count);
        Assert.All(results, r => Assert.True(r.ResultingBalance >= 0));
    }

    [Fact]
    public void FindBestCombinations_BenchPlayers_CostNothingAndGoFirst()
    {
        var results = Find(BuildSquad(), balance: -1_500_000);

        // ab4 und tw2 sitzen auf der Bank, ab4 ist der schwächere. Für tw1 käme tw2 ins Tor.
        Assert.Equal([["ab4"], ["tw2"], ["tw1"]], results.Select(r => r.PlayerIds));
        Assert.Equal([0, 0, 5], results.Select(r => r.LostExpectedPoints));
        Assert.All(results, r => Assert.Equal(0, r.OpenSlots));
    }

    [Fact]
    public void FindBestCombinations_StartProbability_DecidesWhoIsNeeded()
    {
        var squad = BuildSquad();
        squad[10] = squad[10] with { StartProbability = 0 }; // st1, bester Spieler, fällt aus

        var results = Find(squad, balance: -4_500_000);

        // Beste Elf ohne ihn ist 4-4-2; sein Verkauf kostet nichts.
        Assert.Equal(["st1"], results[0].PlayerIds);
        Assert.Equal(0, results[0].LostExpectedPoints);
    }

    [Fact]
    public void FindBestCombinations_NeverListsPlayersTheTargetDoesNotNeed()
    {
        var squad = BuildSquad();
        squad.Add(Player("minus", 2, 500_000, -12));

        var results = Find(squad, balance: -4_500_000, maxResults: 1000);

        Assert.NotEmpty(results);
        Assert.All(results, r => Assert.All(r.PlayerIds, id =>
            Assert.True(r.ResultingBalance - squad.Single(p => p.PlayerId == id).MarketValue < 0, $"{id} müsste nicht verkauft werden")));
    }

    [Fact]
    public void FindBestCombinations_KeepsAnElevenWheneverPossible()
    {
        // Zwölf Spieler: mf4 und st3 zusammen brächten das Geld auch, aber dann fehlt einer. Nur der
        // teure mf5 lässt die Elf vollzählig.
        var squad = BuildSquad().Where(p => p.PlayerId is not ("tw2" or "ab4")).Append(Player("mf5", 3, 9_000_000, 68)).ToList();

        var results = Find(squad, balance: -6_000_000, maxResults: 1000);

        Assert.Equal(["mf5"], Assert.Single(results).PlayerIds);
        Assert.Equal((28, 0), (results[0].LostExpectedPoints, results[0].OpenSlots));
    }

    [Fact]
    public void FindBestCombinations_ExactlyElevenPlayers_SaysThatOneWillBeMissing()
    {
        // Lieber mit zehn Mann als im Minus: Dann gäbe es gar keine Punkte.
        var squad = BuildSquad().Where(p => p.PlayerId is not ("tw2" or "ab4")).ToList();

        var results = Find(squad, balance: -3_500_000);

        Assert.Equal(["mf4"], results[0].PlayerIds);
        Assert.All(results, r => Assert.Equal(1, r.OpenSlots));
        Assert.Equal(40, results[0].LostExpectedPoints);
    }

    [Fact]
    public void FindBestCombinations_WouldNeedMandatoryPlayers_ReturnsEmptyRatherThanViolatingFormation()
    {
        // Mindestbesetzung 1 TW, 3 ABW, 2 MF, 1 ST: So viel Geld bringt nur ein Kader, dem danach
        // eine ganze Reihe fehlt.
        Assert.Empty(Find(BuildSquad(), balance: -30_000_000));
    }

    [Fact]
    public void FindBestCombinations_LockedPlayer_NeverIncludedButStillFindsAlternative()
    {
        var squad = BuildSquad();
        squad[5] = squad[5] with { Locked = true }; // ab4

        var results = Find(squad, balance: -1_500_000);

        Assert.Equal(["tw2"], results[0].PlayerIds);
        Assert.All(results, r => Assert.DoesNotContain("ab4", r.PlayerIds));
    }

    [Fact]
    public void FindBestCombinations_NoFeasibleCombination_ReturnsEmptyList()
    {
        // Unmöglich hoher Zielbetrag, selbst der gesamte Kaderwert reicht nicht.
        Assert.Empty(Find(BuildSquad(), balance: -1_000_000_000));
    }

    /// <summary>Der Verlust ist genau das, was der Aufstellungs-Optimierer nach dem Verkauf weniger findet.</summary>
    [Fact]
    public void FindBestCombinations_LostPoints_MatchTheLineupOptimizer()
    {
        var random = new Random(20261227);
        for (var round = 0; round < 40; round++)
        {
            var squad = new[] { 1, 1, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 4, 4, 4 }
                .Select((position, index) => Player(
                    $"p{index}", position, random.Next(1, 20) * 500_000, random.Next(-20, 200), random.Next(0, 6) / 5.0, random.Next(8) == 0))
                .ToList();
            var elevenNow = Eleven(squad);

            var results = Find(squad, balance: -random.Next(1, 25) * 500_000, maxResults: int.MaxValue);

            Assert.NotEmpty(results);
            Assert.All(results.Where(r => r.OpenSlots == 0), r =>
                Assert.Equal(elevenNow - Eleven(squad.Where(p => !r.PlayerIds.Contains(p.PlayerId))), r.LostExpectedPoints, 4));
            Assert.Equal(results.OrderBy(r => r.LostExpectedPoints).Select(r => r.LostExpectedPoints), results.Select(r => r.LostExpectedPoints));
        }
    }

    private static double Eleven(IEnumerable<SellCandidate> squad) =>
        LineupOptimizer.FindBestLineup(
            [.. squad.Select(p => new LineupCandidate(p.PlayerId, p.PlayerName, p.Position, p.ExpectedPoints, p.StartProbability, Injured: false))])!
            .Value.TotalExpectedPoints;
}
