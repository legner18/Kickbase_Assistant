namespace KickbaseAssistant.Domain.Users;

public enum AppUserStatus
{
    /// <summary>Hat sich angemeldet, wartet auf Freigabe durch einen Admin.</summary>
    Pending,

    Approved,

    Blocked,
}

/// <summary>Zustand des Kickbase-Logins eines Kontos im Admin-Bereich.</summary>
public enum KickbaseLoginState
{
    Ok,

    /// <summary>Die letzte Prüfung ist fehlgeschlagen, z. B. weil Kickbase nicht erreichbar war.</summary>
    Failed,

    PasswordRejected,

    /// <summary>Die letzte Prüfung ist zu lange her - vermutlich läuft der Worker nicht.</summary>
    Outdated,

    NotChecked,

    /// <summary>Konto nicht freigegeben, der Worker prüft es nicht.</summary>
    Paused,
}

/// <summary>
/// Ein Benutzer ist ein Kickbase-Konto. Die Id ist die Kickbase-User-Id, damit sie direkt mit
/// ManagerId in Ligen, Kadern und Transfers übereinstimmt. Das Kickbase-Passwort liegt
/// verschlüsselt hier, weil der Worker sich alle 7 Tage neu bei Kickbase anmelden muss, um für
/// dieses Konto weiter Daten und Alarme zu laden.
/// </summary>
public class AppUser
{
    public const int MaxCheckErrorLength = 500;

    /// <summary>Zwei ausgefallene Prüfungen plus etwas Luft.</summary>
    private static readonly TimeSpan KickbaseCheckValidFor = TimeSpan.FromMinutes(40);

    public required string Id { get; set; }

    public required string Email { get; set; }

    public required string Name { get; set; }

    /// <summary>Kickbase-Passwort, verschlüsselt mit dem Server-Schlüssel (Accounts:EncryptionKey).</summary>
    public string EncryptedPassword { get; set; } = string.Empty;

    public AppUserStatus Status { get; set; } = AppUserStatus.Pending;

    /// <summary>Darf neue Konten freigeben und sperren.</summary>
    public bool IsAdmin { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }

    /// <summary>
    /// Gesetzt, wenn Kickbase das gespeicherte Passwort abgelehnt hat (z. B. dort geändert). Bis zur
    /// nächsten Anmeldung in der App lädt der Worker für dieses Konto nichts mehr.
    /// </summary>
    public DateTimeOffset? CredentialsRejectedAt { get; set; }

    /// <summary>Wann die Anmeldung bei Kickbase zuletzt geprüft wurde (KickbaseHealthCheckJob, alle 15 Minuten).</summary>
    public DateTimeOffset? KickbaseCheckedAt { get; set; }

    /// <summary>Fehler der letzten Prüfung, null wenn sie geklappt hat.</summary>
    public string? KickbaseCheckError { get; set; }

    /// <summary>Ob der Worker für dieses Konto Daten bei Kickbase laden darf und kann.</summary>
    public bool CanSync => Status == AppUserStatus.Approved && CredentialsRejectedAt is null && EncryptedPassword.Length > 0;

    /// <summary>Ob Kickbase das Konto gerade annimmt, nach der letzten Prüfung des Workers.</summary>
    public KickbaseLoginState KickbaseLoginAt(DateTimeOffset now)
    {
        if (Status != AppUserStatus.Approved)
        {
            return KickbaseLoginState.Paused;
        }

        if (CredentialsRejectedAt is not null)
        {
            return KickbaseLoginState.PasswordRejected;
        }

        if (KickbaseCheckedAt is null)
        {
            return KickbaseLoginState.NotChecked;
        }

        if (now - KickbaseCheckedAt > KickbaseCheckValidFor)
        {
            return KickbaseLoginState.Outdated;
        }

        return KickbaseCheckError is null ? KickbaseLoginState.Ok : KickbaseLoginState.Failed;
    }
}
