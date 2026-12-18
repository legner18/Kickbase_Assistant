using KickbaseAssistant.Domain.Leagues;

namespace KickbaseAssistant.Domain.Tests.Leagues;

public class TransferHistorySyncTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 18, 0, 0, TimeSpan.Zero);

    private static TransferKey Key(LedgerTransfer transfer) => new(transfer.PlayerId, transfer.Type, transfer.OccurredAt);

    [Fact]
    public void FindNew_OnlyTransfersNotStoredYet()
    {
        var oldBuy = new LedgerTransfer("p1", "Leo Mitte", TransferType.Buy, 9_000_000, Now.AddDays(-3));
        var newSell = new LedgerTransfer("p1", "Leo Mitte", TransferType.Sell, 9_500_000, Now);
        var newBuy = new LedgerTransfer("p2", "Tim Sturm", TransferType.Buy, 4_200_000, Now.AddMinutes(-2));

        var added = TransferHistorySync.FindNew([newSell, newBuy, oldBuy], Key, [Key(oldBuy)]);

        Assert.Equal([newSell, newBuy], added);
    }

    [Fact]
    public void FindNew_SamePlayerAndTimeButOtherDirection_IsNew()
    {
        var buy = new LedgerTransfer("p1", "Leo Mitte", TransferType.Buy, 9_000_000, Now);
        var sell = buy with { Type = TransferType.Sell };

        Assert.Equal([sell], TransferHistorySync.FindNew([sell], Key, [Key(buy)]));
    }

    [Fact]
    public void FindNew_SameInstantInOtherOffset_IsKnown()
    {
        var stored = new LedgerTransfer("p1", "Leo Mitte", TransferType.Buy, 9_000_000, Now);
        var fetched = stored with { OccurredAt = Now.ToOffset(TimeSpan.FromHours(1)) };

        Assert.Empty(TransferHistorySync.FindNew([fetched], Key, [Key(stored)]));
    }

    [Fact]
    public void FindNew_DuplicateInHistory_Once()
    {
        var buy = new LedgerTransfer("p1", "Leo Mitte", TransferType.Buy, 9_000_000, Now);

        Assert.Single(TransferHistorySync.FindNew([buy, buy], Key, []));
    }

    [Fact]
    public void BudgetChange_BuysCost_SalesBring()
    {
        var change = TransferHistorySync.BudgetChange([(TransferType.Buy, 9_000_000), (TransferType.Sell, 2_500_000)]);

        Assert.Equal(-6_500_000, change);
    }

    [Fact]
    public void BudgetChange_NoTransfers_Zero()
    {
        Assert.Equal(0, TransferHistorySync.BudgetChange([]));
    }
}
