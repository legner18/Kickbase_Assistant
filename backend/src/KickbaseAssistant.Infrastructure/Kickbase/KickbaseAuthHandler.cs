using System.Net;
using System.Net.Http.Headers;

namespace KickbaseAssistant.Infrastructure.Kickbase;

/// <summary>
/// Hängt den Kickbase-Token des Kontos aus <see cref="KickbaseAccountContext"/> an jede Anfrage
/// und versucht es bei 401 einmal mit einem frisch geholten Token.
/// </summary>
public class KickbaseAuthHandler(KickbaseTokenProvider tokenProvider) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (KickbaseAccountContext.ExplicitToken is { } explicitToken)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", explicitToken);
            return await base.SendAsync(request, ct);
        }

        var userId = KickbaseAccountContext.UserId;
        var token = await tokenProvider.GetTokenAsync(userId, forceRefresh: false, ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // Den Body vorher sichern: nach dem ersten Senden ist er verbraucht, die Wiederholung
        // (z. B. eines Gebots) braucht ihn aber noch einmal.
        var body = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(ct);

        var response = await base.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        var refreshedToken = await tokenProvider.GetTokenAsync(userId, forceRefresh: true, ct);
        using var retry = CloneRequest(request, body, refreshedToken);
        return await base.SendAsync(retry, ct);
    }

    internal static HttpRequestMessage CloneRequest(HttpRequestMessage original, byte[]? body, string token)
    {
        var clone = new HttpRequestMessage(original.Method, original.RequestUri) { Version = original.Version };
        foreach (var header in original.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (body is not null)
        {
            clone.Content = new ByteArrayContent(body);
            foreach (var header in original.Content!.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        clone.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return clone;
    }
}
