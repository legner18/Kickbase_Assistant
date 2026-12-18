using System.Net;
using KickbaseAssistant.Infrastructure.Kickbase;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <summary>Zählt jeden Aufruf bei Kickbase mit seinem Ergebnis. Sitzt ganz innen, direkt vor dem Netz.</summary>
public class KickbaseCallCountingHandler(KickbaseCallCounter counter, TimeProvider timeProvider) : DelegatingHandler
{
    /// <summary>Etwas unter dem Zeitlimit der Clients: danach war es kein Abbruch durch den Aufrufer mehr.</summary>
    private static readonly TimeSpan TimeoutFrom = KickbaseHttpClientNames.Timeout - TimeSpan.FromSeconds(1);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var started = timeProvider.GetTimestamp();
        try
        {
            var response = await base.SendAsync(request, ct);
            var result = Judge(request, response.StatusCode);
            counter.Count(result, result is KickbaseCallResult.Failed or KickbaseCallResult.Blocked
                ? Describe(request, $"HTTP {(int)response.StatusCode}")
                : null);
            return response;
        }
        catch (OperationCanceledException)
        {
            if (timeProvider.GetElapsedTime(started) >= TimeoutFrom)
            {
                counter.Count(KickbaseCallResult.Failed, Describe(request, "Keine Antwort"));
            }
            else
            {
                counter.Count(KickbaseCallResult.Neutral);
            }

            throw;
        }
        catch (HttpRequestException ex)
        {
            counter.Count(KickbaseCallResult.Failed, Describe(request, $"Nicht erreichbar ({ex.Message})"));
            throw;
        }
    }

    internal static KickbaseCallResult Judge(HttpRequestMessage request, HttpStatusCode status)
    {
        if (status == HttpStatusCode.TooManyRequests)
        {
            return KickbaseCallResult.Blocked;
        }

        if ((int)status < 400)
        {
            return KickbaseCallResult.Succeeded;
        }

        if ((int)status >= 500)
        {
            return KickbaseCallResult.Failed;
        }

        // Ein falsches Passwort beim Anmelden oder ein abgelehntes Gebot ist kein Fehler von Kickbase, und
        // einen abgelaufenen Token erneuert KickbaseAuthHandler von selbst.
        if (request.Method != HttpMethod.Get || status == HttpStatusCode.Unauthorized)
        {
            return KickbaseCallResult.Neutral;
        }

        return status == HttpStatusCode.Forbidden ? KickbaseCallResult.Blocked : KickbaseCallResult.Failed;
    }

    private static string Describe(HttpRequestMessage request, string problem) =>
        $"{problem}: {request.Method} {request.RequestUri?.AbsolutePath}";
}
