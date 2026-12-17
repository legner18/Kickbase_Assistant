namespace KickbaseAssistant.Infrastructure.Auth;

/// <summary>Sitzungen nach der Anmeldung mit dem Kickbase-Konto.</summary>
public class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>Wie lange eine Anmeldung ohne Benutzung gültig bleibt.</summary>
    public int SessionLifetimeDays { get; set; } = 180;

    /// <summary>Cookie nur über https senden. Lokal (http://localhost) abschalten.</summary>
    public bool SecureCookie { get; set; } = true;

    /// <summary>
    /// Pfad des Cookies. Auf dem Server der versteckte Pfad der Web-App (z. B. <c>/abc/</c>), damit
    /// andere Seiten derselben Domain das Cookie nicht bekommen. Steht nur in der Server-Konfiguration.
    /// </summary>
    public string CookiePath { get; set; } = "/";

    public TimeSpan SessionLifetime => TimeSpan.FromDays(Math.Max(1, SessionLifetimeDays));
}
