using KickbaseAssistant.Infrastructure.Market;
using KickbaseAssistant.Infrastructure.Tests.Kickbase;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Infrastructure.Tests.Market;

public class KickbaseCallTests
{
    private const string Url = "http://kickbase.test/";

    [Fact]
    public async Task RunAsync_WithoutAnswerInTime_ReportsKickbaseAsUnreachable()
    {
        using var client = new HttpClient(new SilentHandler()) { Timeout = TimeSpan.FromMilliseconds(50) };

        var error = await Assert.ThrowsAsync<MarketActionException>(() =>
            KickbaseCall.RunAsync("1", "Bieten", () => client.GetStringAsync(Url), NullLogger.Instance));

        Assert.Equal(502, error.StatusCode);
        Assert.Equal("Kickbase ist gerade nicht erreichbar. Bitte später noch einmal versuchen.", error.Message);
    }

    [Fact]
    public async Task RunAsync_WhenTheCallerGivesUp_IsNotAKickbaseError()
    {
        using var client = new HttpClient(new SilentHandler());
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            KickbaseCall.RunAsync("1", "Bieten", () => client.GetStringAsync(Url, caller.Token), NullLogger.Instance));
    }
}
