namespace KickbaseAssistant.Infrastructure.Users;

/// <summary>
/// Schlüssel, mit dem die Kickbase-Passwörter der Benutzer verschlüsselt in der Datenbank liegen.
/// Api und Worker brauchen denselben Wert (32 Bytes als Base64, z. B. <c>openssl rand -base64 32</c>).
/// Geht er verloren, müssen sich alle Benutzer einmal neu anmelden.
/// </summary>
public class AccountOptions
{
    public const string SectionName = "Accounts";

    public string EncryptionKey { get; set; } = string.Empty;
}
