using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace KickbaseAssistant.Infrastructure.Kickbase;

public record KickbaseLoginResult(string Token, DateTimeOffset ExpiresAt);

/// <summary>Kickbase hat E-Mail oder Passwort abgelehnt.</summary>
public class KickbaseLoginRejectedException(string message) : Exception(message);

/// <summary>
/// Login gegen die inoffizielle Kickbase-Api. Das Token-Feld hieß je nach Api-Version "token" oder
/// "tkn"; die Gültigkeit steht im JWT (bisher 7 Tage).
/// </summary>
public class KickbaseLoginClient(IHttpClientFactory httpClientFactory)
{
    private static readonly TimeSpan FallbackTokenLifetime = TimeSpan.FromHours(1);

    /// <exception cref="KickbaseLoginRejectedException">Falsche Zugangsdaten.</exception>
    /// <exception cref="HttpRequestException">Kickbase nicht erreichbar oder anderer Fehler.</exception>
    public async Task<KickbaseLoginResult> LoginAsync(string email, string password, CancellationToken ct)
    {
        using var client = httpClientFactory.CreateClient(KickbaseHttpClientNames.Anonymous);
        using var response = await client.PostAsJsonAsync("/v4/user/login", new { em = email, pass = password }, ct);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
        {
            throw new KickbaseLoginRejectedException($"Kickbase hat die Anmeldung abgelehnt ({(int)response.StatusCode}).");
        }

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var token = TryGetToken(doc.RootElement)
            ?? throw new InvalidOperationException(
                "Kickbase-Login-Antwort enthielt kein erkennbares Token-Feld (weder 'token' noch 'tkn'). " +
                "Die inoffizielle API hat sich vermutlich geändert - Antwort-Payload prüfen.");
        return new KickbaseLoginResult(token, TryGetExpiryFromJwt(token) ?? DateTimeOffset.UtcNow + FallbackTokenLifetime);
    }

    private static string? TryGetToken(JsonElement root)
    {
        foreach (var fieldName in new[] { "token", "tkn" })
        {
            if (root.TryGetProperty(fieldName, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }

        return null;
    }

    private static DateTimeOffset? TryGetExpiryFromJwt(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2)
            {
                return null;
            }

            var payload = parts[1];
            var padded = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
            var bytes = Convert.FromBase64String(padded.Replace('-', '+').Replace('_', '/'));
            using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(bytes));
            if (doc.RootElement.TryGetProperty("exp", out var exp) && exp.TryGetInt64(out var expUnix))
            {
                return DateTimeOffset.FromUnixTimeSeconds(expUnix);
            }
        }
        catch (Exception)
        {
            // JWT-Struktur unbekannt/inkompatibel - Fallback-Lebensdauer wird verwendet.
        }

        return null;
    }
}
