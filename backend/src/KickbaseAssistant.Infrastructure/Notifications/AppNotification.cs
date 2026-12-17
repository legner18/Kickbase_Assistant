using System.Text.Json;
using System.Text.Json.Serialization;
using KickbaseAssistant.Domain.Notifications;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Url ist entweder eine volle https-Adresse (öffnet im Browser) oder eine Route der App ohne
/// führenden Schrägstrich, z. B. "kader" - relativ, weil die App unter einem Unterpfad läuft.
/// Silent zeigt die Benachrichtigung ohne Ton und Vibration an (Ruhezeiten).
/// </summary>
public record AppNotification(
    string Title, string Body, string Url = "", string? Tag = null, bool IsUrgent = true, bool Silent = false)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>Während der Ruhezeit des Geräts kommt die Nachricht lautlos und ohne hohe Priorität.</summary>
    public AppNotification ForDevice(PushDevice device, DateTimeOffset now, bool respectQuietHours = true) =>
        respectQuietHours && device.IsQuietAt(now) ? this with { Silent = true, IsUrgent = false } : this;

    /// <summary>
    /// Format, das der Angular-Service-Worker ohne eigenen Code anzeigt und dessen Klick er auswertet
    /// (https://angular.dev/ecosystem/service-workers/push-notifications).
    /// </summary>
    public string ToServiceWorkerJson()
    {
        var isExternal = Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var payload = new
        {
            notification = new
            {
                title = Title,
                body = Body,
                icon = "icons/icon-192.png",
                badge = "icons/badge-96.png",
                lang = "de",
                tag = Tag,
                silent = Silent ? true : (bool?)null,
                data = new
                {
                    onActionClick = new Dictionary<string, object>
                    {
                        ["default"] = new { operation = isExternal ? "openWindow" : "navigateLastFocusedOrOpen", url = Url },
                    },
                },
            },
        };

        return JsonSerializer.Serialize(payload, JsonOptions);
    }
}
