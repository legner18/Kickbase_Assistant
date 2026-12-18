using System.Net;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Monitoring;

namespace KickbaseAssistant.Infrastructure.Tests.Monitoring;

public class KickbaseCallCounterTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 14, 59, 0, TimeSpan.Zero);

    private readonly ManualTimeProvider _time = new(Start);

    [Fact]
    public void Count_SeparatesHoursAndResults()
    {
        var counter = new KickbaseCallCounter(_time);
        counter.Count(KickbaseCallResult.Succeeded);
        counter.Count(KickbaseCallResult.Neutral);
        _time.Advance(TimeSpan.FromMinutes(2));
        counter.Count(KickbaseCallResult.Failed, "HTTP 500");
        counter.Count(KickbaseCallResult.Blocked, "HTTP 429");

        var stats = counter.TakeChanges();

        Assert.Equal([(14, 2, 0, 0), (15, 2, 1, 1)], stats.Select(stat => (stat.Hour.Hour, stat.Calls, stat.Failed, stat.Blocked)));
        Assert.Equal("HTTP 429", stats[1].LastProblem);
        Assert.Empty(counter.TakeChanges());
    }

    [Fact]
    public void PutBack_AddsUpAndKeepsTheNewerProblem()
    {
        var counter = new KickbaseCallCounter(_time);
        counter.Count(KickbaseCallResult.Failed, "alt");
        var notSaved = counter.TakeChanges();
        counter.Count(KickbaseCallResult.Failed, "neu");
        counter.PutBack(notSaved);

        var stat = Assert.Single(counter.TakeChanges());
        Assert.Equal((2, 2, "neu"), (stat.Calls, stat.Failed, stat.LastProblem));
    }

    [Theory]
    [InlineData("GET", HttpStatusCode.OK, KickbaseCallResult.Succeeded)]
    [InlineData("GET", HttpStatusCode.ServiceUnavailable, KickbaseCallResult.Failed)]
    [InlineData("GET", HttpStatusCode.NotFound, KickbaseCallResult.Failed)]
    [InlineData("GET", HttpStatusCode.Forbidden, KickbaseCallResult.Blocked)]
    [InlineData("POST", HttpStatusCode.TooManyRequests, KickbaseCallResult.Blocked)]
    // Abgelaufener Token, falsches Passwort, abgelehntes Gebot: Kickbase selbst geht es gut.
    [InlineData("GET", HttpStatusCode.Unauthorized, KickbaseCallResult.Neutral)]
    [InlineData("POST", HttpStatusCode.Forbidden, KickbaseCallResult.Neutral)]
    [InlineData("POST", HttpStatusCode.BadRequest, KickbaseCallResult.Neutral)]
    public void Judge(string method, HttpStatusCode status, KickbaseCallResult expected) =>
        Assert.Equal(expected, KickbaseCallCountingHandler.Judge(new HttpRequestMessage(new HttpMethod(method), "https://kickbase.example/v4/x"), status));

    [Fact]
    public async Task Handler_CountsTimeoutsButNotCallersGivingUp()
    {
        var counter = new KickbaseCallCounter(_time);

        await CallAsync(TimeSpan.FromSeconds(20));
        Assert.Equal((1, 1), Numbers());
        await CallAsync(TimeSpan.FromSeconds(2));
        Assert.Equal((1, 0), Numbers());

        (int Calls, int Failed) Numbers()
        {
            var stat = Assert.Single(counter.TakeChanges());
            return (stat.Calls, stat.Failed);
        }

        async Task CallAsync(TimeSpan cancelledAfter)
        {
            var inner = new CancelledHandler(() => _time.Advance(cancelledAfter));
            using var client = new HttpMessageInvoker(new KickbaseCallCountingHandler(counter, _time) { InnerHandler = inner });
            await Assert.ThrowsAsync<TaskCanceledException>(
                () => client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://kickbase.example/v4/x"), CancellationToken.None));
        }
    }

    [Fact]
    public void StateOf_LooksAtWhatHappenedLast()
    {
        Assert.Equal(KickbaseState.Unknown, KickbaseCallStat.StateOf([], Start));
        Assert.Equal(KickbaseState.Ok, StateOf(success: -1, failed: -5, blocked: null));
        Assert.Equal(KickbaseState.Failing, StateOf(success: -5, failed: -1, blocked: null));
        // Eine Sperre gilt noch eine Weile, auch wenn ein einzelner Aufruf wieder durchkam.
        Assert.Equal(KickbaseState.Blocked, StateOf(success: -1, failed: null, blocked: -5));
        Assert.Equal(KickbaseState.Ok, StateOf(success: -1, failed: null, blocked: -30));

        static KickbaseState StateOf(int? success, int? failed, int? blocked) => KickbaseCallStat.StateOf(
        [
            new KickbaseCallStat { Source = "Worker", LastSuccessAt = At(success), LastBlockedAt = At(blocked) },
            new KickbaseCallStat { Source = "Api", LastFailedAt = At(failed) },
        ], Start);

        static DateTimeOffset? At(int? minutes) => minutes is null ? null : Start.AddMinutes(minutes.Value);
    }

    private sealed class CancelledHandler(Action beforeCancel) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            beforeCancel();
            throw new TaskCanceledException();
        }
    }
}
