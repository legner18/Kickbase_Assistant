using KickbaseAssistant.Domain.Players;
using Xunit;

namespace KickbaseAssistant.Domain.Tests.Players;

public class SendingOffsTests
{
    [Theory]
    [InlineData("Rote Karte", -50, SendingOff.Red)]
    [InlineData("Platzverweis", 0, SendingOff.Red)]
    [InlineData("Gelb-Rote Karte", -25, SendingOff.YellowRed)]
    [InlineData("gelbrote karte", -25, SendingOff.YellowRed)]
    [InlineData("Gelbe Karte", -12, null)]
    [InlineData("Protest", -1, null)]
    [InlineData("Rote Karte herausgeholt", 20, null)]
    [InlineData(null, -5, null)]
    public void FromEvent_RecognizesOnlySendingOffs(string? title, int points, SendingOff? expected) =>
        Assert.Equal(expected, SendingOffs.FromEvent(title, points));
}
