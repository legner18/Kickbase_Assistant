using KickbaseAssistant.Domain.Leagues;

namespace KickbaseAssistant.Domain.Tests.Leagues;

public class TransferLedgerTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    private static LedgerTransfer Buy(string playerId, int price, int day) =>
        new(playerId, playerId, TransferType.Buy, price, Start.AddDays(day));

    private static LedgerTransfer Sell(string playerId, int price, int day) =>
        new(playerId, playerId, TransferType.Sell, price, Start.AddDays(day));

    private static readonly Dictionary<string, AssignedValue> NoAssigned = [];

    [Fact]
    public void FindAcquisitions_AfterSellAndRebuy_UsesTheNewPurchase()
    {
        // Gekauft für 19 Mio., verkauft, für 24,7 Mio. zurückgekauft (Reihenfolge im Log egal).
        LedgerTransfer[] transfers = [Sell("stiller", 20_100_000, 7), Buy("stiller", 24_700_000, 33), Buy("stiller", 19_250_000, 0)];

        var result = TransferLedger.FindAcquisitions(transfers, ["stiller"], NoAssigned);

        Assert.Equal(new Acquisition(AcquisitionKind.Bought, 24_700_000, Start.AddDays(33)), result["stiller"]);
        Assert.Equal(300_000d, result["stiller"].ProfitAt(25_000_000));
    }

    [Fact]
    public void FindAcquisitions_WhenTheLastTransferIsASale_ReturnsNoValueInsteadOfTheOldPurchase()
    {
        // Kader ist schon wieder da, der neue Kauf aber noch nicht erfasst - oder der Kader eines
        // anderen Managers ist älter als sein Verkauf.
        LedgerTransfer[] transfers = [Buy("ache", 6_900_000, 0), Sell("ache", 7_600_000, 7)];

        var result = TransferLedger.FindAcquisitions(transfers, ["ache"], NoAssigned);

        Assert.Equal(AcquisitionKind.Sold, result["ache"].Kind);
        Assert.Null(result["ache"].Value);
        Assert.Equal(Start.AddDays(7), result["ache"].SoldAt);
        Assert.Null(result["ache"].ProfitAt(9_000_000));
    }

    [Fact]
    public void FindAcquisitions_StartPlayerWithoutTransfers_UsesAssignedValueOtherwiseUnknown()
    {
        var assigned = new Dictionary<string, AssignedValue> { ["start"] = new(5_000_000, Start) };

        var result = TransferLedger.FindAcquisitions([], ["start", "other"], assigned);

        Assert.Equal(new Acquisition(AcquisitionKind.Assigned, 5_000_000, Start), result["start"]);
        Assert.Equal(AcquisitionKind.Unknown, result["other"].Kind);
        Assert.Null(result["other"].Value);
    }

    [Fact]
    public void FindAcquisitions_IgnoresAssignedValueOncePlayerWasBought()
    {
        var assigned = new Dictionary<string, AssignedValue> { ["p"] = new(5_000_000, Start) };
        LedgerTransfer[] transfers = [Sell("p", 6_000_000, 1), Buy("p", 4_000_000, 5)];

        var result = TransferLedger.FindAcquisitions(transfers, ["p"], assigned);

        Assert.Equal(new Acquisition(AcquisitionKind.Bought, 4_000_000, Start.AddDays(5)), result["p"]);
    }

    [Fact]
    public void FindAcquisitions_OnlyReturnsSquadPlayers()
    {
        LedgerTransfer[] transfers = [Buy("gone", 1_000_000, 0), Sell("gone", 2_000_000, 1), Buy("kept", 3_000_000, 2)];

        var result = TransferLedger.FindAcquisitions(transfers, ["kept"], NoAssigned);

        Assert.Equal(["kept"], result.Keys);
    }

    [Fact]
    public void Build_RealizedProfit_PairsEachSaleWithThePrecedingPurchase()
    {
        LedgerTransfer[] transfers =
        [
            Buy("a", 10_000_000, 0),
            Sell("a", 12_000_000, 3),
            Buy("a", 11_000_000, 5),
            Sell("a", 10_500_000, 8),
            Sell("start", 4_000_000, 2),
            Buy("held", 7_000_000, 4),
        ];

        var ledger = TransferLedger.Build(transfers, [new LedgerSquadPlayer("held", "held", 8_000_000)], NoAssigned);

        Assert.Equal([2_000_000d, -500_000d], ledger.Closed.OrderBy(c => c.SoldAt).Select(c => c.Profit));
        Assert.Equal(1_500_000, ledger.RealizedProfit);
        Assert.Equal(["start"], ledger.SalesWithoutAcquisitionValue);
        Assert.Equal(1_000_000, ledger.UnrealizedProfit);
    }
}
