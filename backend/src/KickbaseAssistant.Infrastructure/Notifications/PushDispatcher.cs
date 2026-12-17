using KickbaseAssistant.Domain.Notifications;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Einziger Einstieg zum Versand an Geräte: Web-Push-Geräte gehen an <see cref="WebPushService"/>,
/// Android-Geräte an <see cref="FcmPushService"/>.
/// </summary>
public class PushDispatcher(WebPushService webPushService, FcmPushService fcmPushService)
{
    public bool IsConfigured => webPushService.IsConfigured || fcmPushService.IsConfigured;

    /// <returns>Anzahl der Geräte, deren Push-Dienst die Nachricht angenommen hat.</returns>
    public async Task<int> SendAsync(
        IReadOnlyCollection<PushDevice> devices,
        AppNotification notification,
        CancellationToken ct = default,
        bool respectQuietHours = true)
    {
        var delivered = await webPushService.SendAsync(devices, notification, ct, respectQuietHours);
        delivered += await fcmPushService.SendAsync(devices, notification, ct, respectQuietHours);
        return delivered;
    }
}
