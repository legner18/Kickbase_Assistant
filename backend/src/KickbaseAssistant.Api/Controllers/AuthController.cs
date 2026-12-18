using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Auth;
using KickbaseAssistant.Infrastructure.Auth;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Anmeldung mit dem Kickbase-Konto. Der Server prüft die Zugangsdaten bei Kickbase und merkt sich
/// das Passwort verschlüsselt, damit er für das Konto weiter laden kann. Die Web-App bekommt ein
/// HttpOnly-Cookie, die Android-App das Token im Antworttext (Bearer-Header, Android-Keystore).
/// </summary>
[ApiController]
[Route("api/auth")]
public class AuthController(
    AppDbContext dbContext,
    KickbaseSignInService signInService,
    CredentialProtector credentialProtector,
    IOptions<AuthOptions> authOptions,
    TimeProvider timeProvider,
    ILogger<AuthController> logger) : ControllerBase
{
    public const string LoginRateLimitPolicy = "login";

    public record LoginRequest(string? Email, string? Password, AuthClient? Client, string? DeviceName);

    public record LoginResponse(string? Token, DateTimeOffset ExpiresAt, UserInfo User);

    public record UserInfo(string Id, string Name, string Email, bool IsAdmin);

    public record AuthStatus(bool Authenticated, UserInfo? User);

    public record SessionInfo(long Id, string DeviceName, AuthClient Client, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt, bool Current);

    /// <summary>Ohne Anmeldung abrufbar: ob angemeldet, und wer.</summary>
    [AllowAnonymous]
    [HttpGet("status")]
    public async Task<AuthStatus> Status(CancellationToken ct)
    {
        if (User.Identity?.IsAuthenticated != true || User.FindFirst(SessionAuthDefaults.UserIdClaim) is null)
        {
            return new AuthStatus(false, null);
        }

        var userId = User.UserId();
        var user = await dbContext.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        return new AuthStatus(true, new UserInfo(user.Id, user.Name, user.Email, user.IsAdmin));
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(LoginRateLimitPolicy)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return Problem("Bitte E-Mail und Passwort deines Kickbase-Kontos eingeben.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (!credentialProtector.IsConfigured)
        {
            return Problem("Auf dem Server fehlt der Schlüssel für die Kickbase-Passwörter (Accounts:EncryptionKey).",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        KickbaseSignInResult result;
        try
        {
            result = await signInService.SignInAsync(request.Email, request.Password, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || KickbaseApiClient.IsTimeout(ex))
        {
            logger.LogWarning(ex, "Kickbase war bei der Anmeldung nicht erreichbar.");
            return Problem("Kickbase ist gerade nicht erreichbar. Versuch es gleich noch einmal.", statusCode: StatusCodes.Status502BadGateway);
        }

        switch (result.Outcome)
        {
            case SignInOutcome.Rejected:
                logger.LogWarning("Kickbase-Anmeldung abgelehnt von {RemoteIp}", HttpContext.Connection.RemoteIpAddress);
                return Problem("E-Mail oder Passwort stimmt nicht (so wie bei Kickbase).", statusCode: StatusCodes.Status401Unauthorized);
            case SignInOutcome.Pending:
                return Problem("Dein Konto wartet auf Freigabe. Du bekommst Zugriff, sobald der Admin dich freigibt.",
                    title: "Pending", statusCode: StatusCodes.Status403Forbidden);
            case SignInOutcome.Blocked:
                return Problem("Dieses Konto ist für den Kickbase Assistant gesperrt.", title: "Blocked", statusCode: StatusCodes.Status403Forbidden);
        }

        var user = result.User!;
        var options = authOptions.Value;
        var now = timeProvider.GetUtcNow();
        await dbContext.AuthSessions.Where(s => s.ExpiresAt <= now).ExecuteDeleteAsync(ct);

        var client = request.Client ?? AuthClient.Web;
        var token = SessionTokens.Create();
        var session = new AuthSession
        {
            UserId = user.Id,
            TokenHash = SessionTokens.Hash(token),
            DeviceName = DeviceNameFor(request.DeviceName, client),
            Client = client,
            CreatedAt = now,
            LastUsedAt = now,
            ExpiresAt = now + options.SessionLifetime,
        };
        dbContext.AuthSessions.Add(session);
        await dbContext.SaveChangesAsync(ct);
        logger.LogInformation("Neue Anmeldung {SessionId} von {UserName} ({Client}, {DeviceName})", session.Id, user.Name, client, session.DeviceName);

        var info = new UserInfo(user.Id, user.Name, user.Email, user.IsAdmin);
        if (client == AuthClient.Web)
        {
            SessionCookie.Append(Response, token, session.ExpiresAt, options);
            return Ok(new LoginResponse(null, session.ExpiresAt, info));
        }

        return Ok(new LoginResponse(token, session.ExpiresAt, info));
    }

    /// <summary>Meldet dieses Gerät ab. Ohne gültige Anmeldung wird nur das Cookie gelöscht.</summary>
    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        if (CurrentSessionId() is { } id)
        {
            await dbContext.AuthSessions.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
        }

        SessionCookie.Delete(Response, authOptions.Value);
        return NoContent();
    }

    /// <summary>Wo der angemeldete Benutzer überall angemeldet ist.</summary>
    [HttpGet("sessions")]
    public async Task<IReadOnlyList<SessionInfo>> Sessions(CancellationToken ct)
    {
        var userId = User.UserId();
        var current = CurrentSessionId();
        var now = timeProvider.GetUtcNow();
        var sessions = await dbContext.AuthSessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.ExpiresAt > now)
            .ToListAsync(ct);
        return sessions
            .OrderByDescending(s => s.LastUsedAt)
            .Select(s => new SessionInfo(s.Id, s.DeviceName, s.Client, s.CreatedAt, s.LastUsedAt, s.Id == current))
            .ToList();
    }

    [HttpDelete("sessions/{id:long}")]
    public async Task<IActionResult> Revoke(long id, CancellationToken ct)
    {
        var userId = User.UserId();
        var deleted = await dbContext.AuthSessions.Where(s => s.Id == id && s.UserId == userId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    private long? CurrentSessionId() =>
        long.TryParse(User.FindFirst(SessionAuthDefaults.SessionIdClaim)?.Value, out var id) ? id : null;

    private string DeviceNameFor(string? requested, AuthClient client)
    {
        var name = requested?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = client == AuthClient.App ? "Android-App" : DescribeBrowser(Request.Headers.UserAgent.ToString());
        }

        return name.Length > 100 ? name[..100] : name;
    }

    /// <summary>Grobe Beschreibung aus dem User-Agent, z. B. "Chrome auf Windows".</summary>
    public static string DescribeBrowser(string userAgent)
    {
        var browser = userAgent switch
        {
            _ when userAgent.Contains("Edg/", StringComparison.Ordinal) => "Edge",
            _ when userAgent.Contains("SamsungBrowser", StringComparison.Ordinal) => "Samsung Internet",
            _ when userAgent.Contains("Firefox/", StringComparison.Ordinal) => "Firefox",
            _ when userAgent.Contains("Chrome/", StringComparison.Ordinal) => "Chrome",
            _ when userAgent.Contains("Safari/", StringComparison.Ordinal) => "Safari",
            _ => "Browser",
        };
        var system = userAgent switch
        {
            _ when userAgent.Contains("Android", StringComparison.Ordinal) => "Android",
            _ when userAgent.Contains("iPhone", StringComparison.Ordinal) || userAgent.Contains("iPad", StringComparison.Ordinal) => "iOS",
            _ when userAgent.Contains("Windows", StringComparison.Ordinal) => "Windows",
            _ when userAgent.Contains("Mac OS", StringComparison.Ordinal) => "macOS",
            _ when userAgent.Contains("Linux", StringComparison.Ordinal) => "Linux",
            _ => null,
        };
        return system is null ? browser : $"{browser} auf {system}";
    }
}
