using KickbaseAssistant.Domain.Leagues;

namespace KickbaseAssistant.Domain.Tests.Leagues;

public class TeamValueHistoryCalculatorTests
{
    private static readonly DateOnly Day1 = new(2026, 12, 1);
    private static readonly DateOnly Day2 = Day1.AddDays(1);
    private static readonly DateOnly Day3 = Day1.AddDays(2);

    private static IReadOnlyList<MarketValuePoint> Values(params int[] perDay) =>
        perDay.Select((value, i) => new MarketValuePoint(Day1.AddDays(i), value)).ToList();

    [Fact]
    public void Calculate_WithoutTransfers_SumsTheCurrentSquadPerDay()
    {
        var histories = new Dictionary<string, IReadOnlyList<MarketValuePoint>>
        {
            ["a"] = Values(100, 110, 120),
            ["b"] = Values(50, 50, 40),
        };

        var result = TeamValueHistoryCalculator.Calculate(["a", "b"], [], histories, Day1, Day3);

        Assert.Equal([150L, 160L, 160L], result.Select(p => p.TeamValue));
        Assert.Equal([Day1, Day2, Day3], result.Select(p => p.Date));
    }

    [Fact]
    public void Calculate_RemovesPlayersBoughtLaterAndAddsPlayersSoldLater()
    {
        var histories = new Dictionary<string, IReadOnlyList<MarketValuePoint>>
        {
            ["kept"] = Values(100, 100, 100),
            ["bought"] = Values(30, 30, 30),
            ["sold"] = Values(70, 70, 70),
        };
        // Heute im Kader: kept + bought. "bought" kam an Tag 3, "sold" ging an Tag 2.
        SquadChange[] changes =
        [
            new("bought", TransferType.Buy, Day3),
            new("sold", TransferType.Sell, Day2),
        ];

        var result = TeamValueHistoryCalculator.Calculate(["kept", "bought"], changes, histories, Day1, Day3);

        Assert.Equal([170L, 100L, 130L], result.Select(p => p.TeamValue));
    }

    [Fact]
    public void Calculate_HandlesAPlayerBoughtAndSoldAgain()
    {
        var histories = new Dictionary<string, IReadOnlyList<MarketValuePoint>>
        {
            ["x"] = Values(10, 10, 10),
            ["y"] = Values(5, 5, 5),
        };
        // "x" an Tag 2 gekauft und an Tag 3 wieder verkauft.
        SquadChange[] changes =
        [
            new("x", TransferType.Buy, Day2),
            new("x", TransferType.Sell, Day3),
        ];

        var result = TeamValueHistoryCalculator.Calculate(["y"], changes, histories, Day1, Day3);

        Assert.Equal([5L, 15L, 5L], result.Select(p => p.TeamValue));
    }

    [Fact]
    public void Calculate_UsesTheLastKnownValueAndCountsMissingPlayers()
    {
        var histories = new Dictionary<string, IReadOnlyList<MarketValuePoint>>
        {
            ["a"] = [new MarketValuePoint(Day1, 100)],
        };

        var result = TeamValueHistoryCalculator.Calculate(["a", "unknown"], [], histories, Day1, Day2);

        Assert.All(result, p => Assert.Equal(100L, p.TeamValue));
        Assert.All(result, p => Assert.Equal(1, p.MissingPlayers));
    }

    [Fact]
    public void Calculate_SkipsDaysWithoutAnyKnownValue()
    {
        var histories = new Dictionary<string, IReadOnlyList<MarketValuePoint>>
        {
            ["a"] = [new MarketValuePoint(Day3, 100)],
        };

        var result = TeamValueHistoryCalculator.Calculate(["a"], [], histories, Day1, Day3);

        Assert.Equal([Day3], result.Select(p => p.Date));
    }
}
