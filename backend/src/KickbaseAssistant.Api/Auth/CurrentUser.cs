using System.Security.Claims;

namespace KickbaseAssistant.Api.Auth;

public static class CurrentUser
{
    /// <summary>Kickbase-User-Id des angemeldeten Benutzers.</summary>
    /// <exception cref="InvalidOperationException">Auf einer Route ohne Anmeldung aufgerufen.</exception>
    public static string UserId(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(SessionAuthDefaults.UserIdClaim)
        ?? throw new InvalidOperationException("Kein angemeldeter Benutzer.");

    public static bool IsAdmin(this ClaimsPrincipal principal) =>
        principal.IsInRole(SessionAuthDefaults.AdminRole);
}
