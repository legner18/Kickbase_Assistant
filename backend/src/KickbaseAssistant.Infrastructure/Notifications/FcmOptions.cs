namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Zugang zu Firebase Cloud Messaging für die Android-App. Der Dienstkonto-Schlüssel kommt aus der
/// Firebase-Konsole (Projekteinstellungen, Dienstkonten) und ist geheim: nie ins Repo.
/// </summary>
public class FcmOptions
{
    public const string SectionName = "Firebase";

    /// <summary>Pfad zur Dienstkonto-JSON-Datei auf dem Server.</summary>
    public string CredentialsPath { get; set; } = string.Empty;

    /// <summary>Alternativ der Inhalt der JSON-Datei, z. B. aus einer Umgebungsvariable.</summary>
    public string CredentialsJson { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(CredentialsPath) || !string.IsNullOrWhiteSpace(CredentialsJson);
}
