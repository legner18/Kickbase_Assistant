using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using KickbaseAssistant.Domain.Auth;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Auth;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Realtime;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Api.Auth;

public static class SessionAuthDefaults
{
    public const string Scheme = "Session";
    public const string CookieName = "ka_session";
    public const string SessionIdClaim = "ka_session_id";
    public const string ClientClaim = "ka_client";
    public const string LivePublisherRole = "LivePublisher";
    public const string UserIdClaim = "ka_user_id";
    public const string AdminRole = "Admin";
    public const string AdminPolicy = "Admin";

    /// <summary>Wie oft eine benutzte Sitzung ihren Ablauf nach hinten schiebt.</summary>
    public static readonly TimeSpan TouchInterval = TimeSpan.FromHours(1);
}

/// <summary>
/// Prüft das Sitzungs-Token aus dem Header <c>Authorization: Bearer …</c> (Android-App) oder aus
/// dem Cookie <see cref="SessionAuthDefaults.CookieName"/> (Web-App). Der Worker meldet sich am
/// Live-Hub weiter mit dem LiveHub-PublishKey an, nur für Pfade unter /hubs.
/// </summary>
public class SessionAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    AppDbContext dbContext,
    IOptions<AuthOptions> authOptions,
    IOptions<LiveHubOptions> liveHubOptions,
    TimeProvider timeProvider)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (IsLivePublisher())
        {
            var publisher = new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "worker"), new Claim(ClaimTypes.Role, SessionAuthDefaults.LivePublisherRole)],
                SessionAuthDefaults.Scheme);
            return Success(publisher);
        }

        var token = ReadToken();
        if (token is null)
        {
            return AuthenticateResult.NoResult();
        }

        var tokenHash = SessionTokens.Hash(token);
        var session = await dbContext.AuthSessions.FirstOrDefaultAsync(s => s.TokenHash == tokenHash, Context.RequestAborted);
        var user = session is null ? null : await dbContext.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == session.UserId, Context.RequestAborted);
        var now = timeProvider.GetUtcNow();
        if (session is null || user is null || user.Status != AppUserStatus.Approved || !session.IsValidAt(now))
        {
            return AuthenticateResult.Fail("Die Anmeldung ist abgelaufen oder wurde abgemeldet.");
        }

        if (session.Touch(now, authOptions.Value.SessionLifetime, SessionAuthDefaults.TouchInterval))
        {
            await dbContext.SaveChangesAsync(Context.RequestAborted);
            if (session.Client == AuthClient.Web)
            {
                SessionCookie.Append(Response, token, session.ExpiresAt, authOptions.Value);
            }
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(SessionAuthDefaults.UserIdClaim, user.Id),
            new Claim(SessionAuthDefaults.SessionIdClaim, session.Id.ToString()),
            new Claim(SessionAuthDefaults.ClientClaim, session.Client.ToString()),
        ], SessionAuthDefaults.Scheme);
        if (user.IsAdmin)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, SessionAuthDefaults.AdminRole));
        }

        return Success(identity);
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }

    private AuthenticateResult Success(ClaimsIdentity identity) =>
        AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SessionAuthDefaults.Scheme));

    private string? ReadToken()
    {
        var header = Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var bearer = header["Bearer ".Length..].Trim();
            return bearer.Length > 0 ? bearer : null;
        }

        return Request.Cookies.TryGetValue(SessionAuthDefaults.CookieName, out var cookie) && !string.IsNullOrWhiteSpace(cookie)
            ? cookie
            : null;
    }

    private bool IsLivePublisher()
    {
        if (!Request.Path.StartsWithSegments("/hubs"))
        {
            return false;
        }

        var expected = liveHubOptions.Value.PublishKey;
        var presented = Request.Headers[LiveHubOptions.PublishKeyHeader].ToString();
        return !string.IsNullOrEmpty(expected) && !string.IsNullOrEmpty(presented)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));
    }
}

public static class SessionCookie
{
    public static void Append(HttpResponse response, string token, DateTimeOffset expiresAt, AuthOptions options) =>
        response.Cookies.Append(SessionAuthDefaults.CookieName, token, Build(expiresAt, options));

    public static void Delete(HttpResponse response, AuthOptions options) =>
        response.Cookies.Delete(SessionAuthDefaults.CookieName, Build(null, options));

    private static CookieOptions Build(DateTimeOffset? expiresAt, AuthOptions options) => new()
    {
        HttpOnly = true,
        Secure = options.SecureCookie,
        SameSite = SameSiteMode.Strict,
        Path = string.IsNullOrWhiteSpace(options.CookiePath) ? "/" : options.CookiePath,
        Expires = expiresAt,
        IsEssential = true,
    };
}
