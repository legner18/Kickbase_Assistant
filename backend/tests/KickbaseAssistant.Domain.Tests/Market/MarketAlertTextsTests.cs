using KickbaseAssistant.Domain.Market;

namespace KickbaseAssistant.Domain.Tests.Market;

public class MarketAlertTextsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);

    private static readonly OwnBid Bid = new("p1", "Leo Mitte", 9_100_000, 8_900_000, Now, Now.AddHours(-3));

    [Fact]
    public void OfferReceived_NamesBidderPriceAndMarketValue()
    {
        var text = MarketAlertTexts.OfferReceived(new ReceivedOffer("k", "p1", "Leo Mitte", "Anna", 9_100_000, 8_900_000));

        Assert.Equal("Neues Gebot auf Leo Mitte", text.Title);
        Assert.Equal("Anna bietet 9.100.000 € (Marktwert 8.900.000 €)", text.Message);
    }

    [Fact]
    public void TransferResult_Won_UsesTransferPrice()
    {
        var transfer = new TransferActivity("p1", "Leo Mitte", Now, 9_150_000, "Lukas", null);

        var text = MarketAlertTexts.TransferResult(Bid, new TransferResultDecision(TransferOutcome.Won, transfer));

        Assert.Equal("Transfer geschafft: Leo Mitte", text.Title);
        Assert.Equal("Leo Mitte gehört dir - für 9.150.000 €.", text.Message);
    }

    [Fact]
    public void TransferResult_WonFromSquad_UsesOwnBid()
    {
        var text = MarketAlertTexts.TransferResult(Bid, new TransferResultDecision(TransferOutcome.Won, null));

        Assert.Equal("Leo Mitte gehört dir - für 9.100.000 €.", text.Message);
    }

    [Fact]
    public void TransferResult_Lost_NamesBuyerIfKnown()
    {
        var transfer = new TransferActivity("p1", "Leo Mitte", Now, 9_500_000, "Anna", null);

        var text = MarketAlertTexts.TransferResult(Bid, new TransferResultDecision(TransferOutcome.Lost, transfer));

        Assert.Equal("Kein Zuschlag: Leo Mitte", text.Title);
        Assert.Equal("Anna bekommt ihn für 9.500.000 €, dein Gebot: 9.100.000 €.", text.Message);
    }

    [Fact]
    public void TransferResult_LostWithoutTransfer()
    {
        var text = MarketAlertTexts.TransferResult(Bid, new TransferResultDecision(TransferOutcome.Lost, null));

        Assert.Equal("Dein Gebot von 9.100.000 € hat nicht gereicht.", text.Message);
    }

    [Theory]
    [InlineData("Anna", null, "Anna kauft Ole Knipser für 11.500.000 €.")]
    [InlineData("Anna", "Ben", "Anna kauft Ole Knipser von Ben für 11.500.000 €.")]
    [InlineData(null, "Ben", "Ben verkauft Ole Knipser für 11.500.000 €.")]
    public void TransferLine(string? buyer, string? seller, string expected)
    {
        var line = MarketAlertTexts.TransferLine(new TransferActivity("p", "Ole Knipser", Now, 11_500_000, buyer, seller));

        Assert.Equal(expected, line);
    }

    [Fact]
    public void TransferLine_BelowOneMillion_ExactAmount()
    {
        var line = MarketAlertTexts.TransferLine(new TransferActivity("p", "Ole Knipser", Now, 850_000, "Anna", null));

        Assert.Equal("Anna kauft Ole Knipser für 850.000 €.", line);
    }

    [Fact]
    public void LeagueTransfers_SeveralInOnePush()
    {
        var transfers = Enumerable.Range(1, 8)
            .Select(i => new TransferActivity($"p{i}", $"Spieler {i}", Now, 1_000_000 * i, "Anna", null))
            .ToList();

        var text = MarketAlertTexts.LeagueTransfers("Bousching", transfers);

        Assert.Equal("8 Transfers in Bousching", text.Title);
        var lines = text.Message.Split('\n');
        Assert.Equal(7, lines.Length);
        Assert.Equal("Anna kauft Spieler 1 für 1.000.000 €.", lines[0]);
        Assert.Equal("… und 2 weitere", lines[^1]);
    }

    [Fact]
    public void LeagueTransfers_Single()
    {
        var text = MarketAlertTexts.LeagueTransfers("Bousching", [new TransferActivity("p", "Ole Knipser", Now, 11_500_000, "Anna", null)]);

        Assert.Equal("Transfer in Bousching", text.Title);
        Assert.Equal("Anna kauft Ole Knipser für 11.500.000 €.", text.Message);
    }
}
