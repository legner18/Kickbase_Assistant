using System.Text.Json;
using System.Text.Json.Serialization;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Url ist entweder eine volle https-Adresse (öffnet im Browser) oder eine Route der App ohne
/// führenden Schrägstrich, z. B. "kader" - relativ, weil die App unter einem Unterpfad läuft.
/// </summary>
public record AppNotification(string Title, string Body, string Url = "", string? Tag = null, bool IsUrgent = true)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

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
