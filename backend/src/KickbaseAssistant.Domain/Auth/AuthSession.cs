namespace KickbaseAssistant.Domain.Auth;

/// <summary>Womit sich ein Gerät angemeldet hat: Browser (Cookie) oder Android-App (Bearer-Token).</summary>
public enum AuthClient
{
    Web,
    App,
}

/// <summary>
/// Eine Anmeldung eines Geräts nach Eingabe des App-Passworts. Gespeichert wird nur der Hash des
/// Tokens; das Token selbst kennt nur das Gerät. Die Sitzung verlängert sich bei Benutzung
/// (gleitender Ablauf), damit man sich auf dem eigenen Handy praktisch nie neu anmelden muss.
/// </summary>
public class AuthSession
{
    public long Id { get; set; }

    /// <summary>Benutzer (Kickbase-User-Id), dem die Zeile gehört.</summary>
    public required string UserId { get; set; }

    /// <summary>SHA-256 des Tokens als Hex, 64 Zeichen.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>Anzeigename, z. B. "Android-App" oder der Browser.</summary>
    public string DeviceName { get; set; } = string.Empty;

    public AuthClient Client { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset LastUsedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public bool IsValidAt(DateTimeOffset now) => now < ExpiresAt;

    /// <summary>
    /// Vermerkt eine Benutzung und verlängert die Sitzung. Schreibt höchstens einmal pro
    /// <paramref name="writeInterval"/>, damit nicht jede Anfrage die Datenbank ändert.
    /// </summary>
    /// <returns>true, wenn sich etwas geändert hat und gespeichert werden muss.</returns>
    public bool Touch(DateTimeOffset now, TimeSpan lifetime, TimeSpan writeInterval)
    {
        if (now - LastUsedAt < writeInterval)
        {
            return false;
        }

        LastUsedAt = now;
        ExpiresAt = now + lifetime;
        return true;
    }
}
