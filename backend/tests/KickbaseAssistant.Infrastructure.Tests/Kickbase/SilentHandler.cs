namespace KickbaseAssistant.Infrastructure.Tests.Kickbase;

/// <summary>Kickbase, das jede Anfrage annimmt und nie antwortet.</summary>
internal sealed class SilentHandler : HttpMessageHandler
{
    private int calls;

    public int Calls => calls;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref calls);
        await Task.Delay(Timeout.Infinite, cancellationToken);
        throw new InvalidOperationException("Nicht erreichbar.");
    }
}
