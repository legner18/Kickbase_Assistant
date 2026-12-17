namespace KickbaseAssistant.Domain.Users;

public enum AppUserStatus
{
    /// <summary>Hat sich angemeldet, wartet auf Freigabe durch einen Admin.</summary>
    Pending,

    Approved,

    Blocked,
}

/// <summary>
/// Ein Benutzer ist ein Kickbase-Konto. Die Id ist die Kickbase-User-Id, damit sie direkt mit
/// ManagerId in Ligen, Kadern und Transfers übereinstimmt. Das Kickbase-Passwort liegt
/// verschlüsselt hier, weil der Worker sich alle 7 Tage neu bei Kickbase anmelden muss, um für
/// dieses Konto weiter Daten und Alarme zu laden.
/// </summary>
public class AppUser
{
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

    /// <summary>Ob der Worker für dieses Konto Daten bei Kickbase laden darf und kann.</summary>
    public bool CanSync => Status == AppUserStatus.Approved && CredentialsRejectedAt is null && EncryptedPassword.Length > 0;
}
