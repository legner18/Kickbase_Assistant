using System.Net;
using System.Text.Json;

namespace KickbaseAssistant.Infrastructure.Kickbase;

/// <summary>
/// Kickbase hat eine schreibende Anfrage (Gebot, Angebot, Aufstellung) abgelehnt. Trägt den
/// Statuscode und den gekürzten Antworttext, damit Log und App sehen, was Kickbase gemeldet hat.
/// </summary>
public class KickbaseRequestException(HttpStatusCode statusCode, string path, string body)
    : HttpRequestException($"Kickbase antwortete auf {path} mit HTTP {(int)statusCode}: {Truncate(body)}", null, statusCode)
{
    public const int MaxBodyLength = 300;

    public string Path { get; } = path;

    /// <summary>Antworttext von Kickbase, auf <see cref="MaxBodyLength"/> Zeichen gekürzt.</summary>
    public string Body { get; } = Truncate(body);

    /// <summary>Deutscher Text für die App.</summary>
    public string UserMessage => StatusCode switch
    {
        HttpStatusCode.TooManyRequests => "Kickbase blockt gerade zu viele Anfragen. Bitte ein paar Minuten warten.",
        HttpStatusCode.Forbidden when Body.Contains("1015") => "Kickbase blockt gerade zu viele Anfragen. Bitte ein paar Minuten warten.",
        HttpStatusCode.Unauthorized => "Die Anmeldung bei Kickbase ist abgelaufen oder ungültig.",
        _ => $"Kickbase hat abgelehnt (HTTP {(int?)StatusCode}){(ErrorText() is { } text ? ": " + text : ".")}",
    };

    /// <summary>Fehlertext aus der Kickbase-Antwort (<c>errMsg</c>, <c>message</c>, <c>err</c>) oder der gekürzte Body.</summary>
    private string? ErrorText()
    {
        if (string.IsNullOrWhiteSpace(Body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(Body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                foreach (var name in new[] { "errMsg", "message", "msg", "err" })
                {
                    if (doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    {
                        return value.ToString();
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Kein JSON (z. B. Cloudflare-Seite) - den gekürzten Text nehmen.
        }

        return Body.Length > 120 ? Body[..120] + "…" : Body;
    }

    private static string Truncate(string body)
    {
        var trimmed = body.Trim();
        return trimmed.Length > MaxBodyLength ? trimmed[..MaxBodyLength] + "…" : trimmed;
    }
}
