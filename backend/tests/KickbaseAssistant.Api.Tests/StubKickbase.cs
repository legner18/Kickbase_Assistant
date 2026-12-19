using System.Net;
using System.Text;

namespace KickbaseAssistant.Api.Tests;

/// <summary>Kickbase mit festen Antworten je Pfad, das sich die Aufrufe merkt.</summary>
internal sealed class StubKickbase : HttpMessageHandler, IHttpClientFactory
{
    public Dictionary<string, string> Answers { get; } = [];
    public Dictionary<string, HttpStatusCode> Failures { get; } = [];

    /// <summary>Scheitert schon vor der Anfrage, z. B. weil das Konto abgelehnt ist.</summary>
    public Exception? Unreachable { get; set; }
    public List<string> Reads { get; } = [];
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

        Reads.Add(path);
        if (Unreachable is not null)
        {
            throw Unreachable;
        }

        return Task.FromResult(Answers.TryGetValue(path, out var json) && !Failures.ContainsKey(path)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
            : new HttpResponseMessage(Failures.GetValueOrDefault(path, HttpStatusCode.NotFound)));
    }
}
