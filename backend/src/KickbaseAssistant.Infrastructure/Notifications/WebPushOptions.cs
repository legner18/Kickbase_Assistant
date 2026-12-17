namespace KickbaseAssistant.Infrastructure.Notifications;

public class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>VAPID-Schlüsselpaar, einmalig erzeugt mit "npx web-push generate-vapid-keys".</summary>
    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;

    /// <summary>Kontakt für die Push-Dienste, muss mit "mailto:" oder "https://" beginnen.</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// Nur an diese Hosts (und ihre Subdomains) wird gesendet. Die Zieladresse kommt vom Browser, ohne
    /// diese Liste könnte ein Aufrufer der Api den Server an beliebige Adressen schicken.
    /// </summary>
    public string[] AllowedHosts { get; set; } =
        ["fcm.googleapis.com", "push.services.mozilla.com", "push.apple.com", "notify.windows.com"];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey) && !string.IsNullOrWhiteSpace(Subject);

    public bool IsAllowedEndpoint(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && AllowedHosts.Any(host =>
            uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
            || uri.Host.EndsWith($".{host}", StringComparison.OrdinalIgnoreCase));
}
