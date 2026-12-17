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

        var response = await base.SendAsync(request, ct);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        var refreshedToken = await tokenProvider.GetTokenAsync(userId, forceRefresh: true, ct);
        return await base.SendAsync(CloneRequest(request, refreshedToken), ct);
    }

    private static HttpRequestMessage CloneRequest(HttpRequestMessage original, string token)
    {
        var clone = new HttpRequestMessage(original.Method, original.RequestUri)
        {
            Content = original.Content,
        };
        clone.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return clone;
    }
}
