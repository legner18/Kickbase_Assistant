using System.Net;
using System.Text;

namespace KickbaseAssistant.Api.Tests;

/// <summary>Kickbase mit festen Antworten je Pfad, das sich schreibende Aufrufe merkt.</summary>
internal sealed class StubKickbase : HttpMessageHandler, IHttpClientFactory
{
    public Dictionary<string, string> Answers { get; } = [];
    public List<string> Writes { get; } = [];

    /// <summary>Nach einem schreibenden Aufruf, um die Antworten an den neuen Stand anzupassen.</summary>
    public Action? OnWrite { get; set; }

    public HttpClient CreateClient(string name) => new(this, disposeHandler: false) { BaseAddress = new Uri("http://kickbase.test") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (request.Method != HttpMethod.Get)
        {
            Writes.Add($"{request.Method} {path}");
            OnWrite?.Invoke();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }

        return Task.FromResult(Answers.TryGetValue(path, out var json)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
