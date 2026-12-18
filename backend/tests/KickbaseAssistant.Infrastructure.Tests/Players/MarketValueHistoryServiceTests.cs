using System.Globalization;
using System.Net;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Infrastructure.Tests.Kickbase;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Infrastructure.Tests.Players;

public class MarketValueHistoryServiceTests
{
    [Theory]
    [InlineData("2026-12-18T08:00:00+01:00", "06:00:00")] // tagsüber höchstens sechs Stunden
    [InlineData("2026-12-18T18:30:00+01:00", "03:30:00")] // abends nur noch bis zum Update
    [InlineData("2026-12-18T21:59:00+01:00", "00:01:00")]
    [InlineData("2026-12-18T22:00:00+01:00", "00:05:00")] // das Update läuft: nur kurz
    [InlineData("2026-12-18T22:44:59+01:00", "00:05:00")]
    [InlineData("2026-12-18T22:45:00+01:00", "06:00:00")]
    [InlineData("2026-12-18T20:00:00+00:00", "01:00:00")] // 21 Uhr in Deutschland, Winterzeit
    [InlineData("2026-07-01T19:00:00+00:00", "01:00:00")] // 21 Uhr in Deutschland, Sommerzeit
    public void CacheDuration_EndsWithNextMarketValueUpdate(string now, string expected)
    {
        var duration = MarketValueHistoryService.CacheDuration(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));

        Assert.Equal(TimeSpan.Parse(expected, CultureInfo.InvariantCulture), duration);
    }

    [Fact]
    public async Task FetchManyAsync_WithoutAnswerInTime_StopsAskingKickbase()
    {
        using var kickbase = new SilentHandler();

        var service = await Fetch40PlayersAsync(kickbase);

        Assert.True(service.KickbaseUnavailable);
        Assert.InRange(kickbase.Calls, 1, 4); // nur die gleichzeitig gestarteten, nicht alle 40
    }

    [Theory]
    [InlineData(503, true)]
    [InlineData(522, true)] // Cloudflare: der Server dahinter antwortet nicht
    [InlineData(429, true)]
    [InlineData(404, false)] // sagt nur etwas über diesen Spieler
    [InlineData(500, false)]
    public async Task FetchManyAsync_WithErrorResponse_StopsOnlyWhenKickbaseIsUnavailable(int status, bool stops)
    {
        using var kickbase = new StatusHandler((HttpStatusCode)status);

        var service = await Fetch40PlayersAsync(kickbase);

        Assert.Equal(stops, service.KickbaseUnavailable);
        Assert.InRange(kickbase.Calls, stops ? 1 : 40, stops ? 4 : 40);
    }

    private static async Task<MarketValueHistoryService> Fetch40PlayersAsync(HttpMessageHandler kickbase)
    {
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var service = new MarketValueHistoryService(
            new KickbaseApiClient(new ClientFactory(kickbase)),
            dbContext: null!, // erst der Rückfall danach braucht die Datenbank
            cache,
            NullLogger<MarketValueHistoryService>.Instance);
        var histories = await service.FetchManyAsync("1", [.. Enumerable.Range(1, 40).Select(id => $"p{id}")], CancellationToken.None);
        Assert.Empty(histories);
        return service;
    }

    private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
    {
        private int calls;

        public int Calls => calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    private sealed class ClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = new Uri("http://kickbase.test"), Timeout = TimeSpan.FromMilliseconds(100) };
    }
}
