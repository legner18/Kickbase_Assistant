using System.Net;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Schickt Benachrichtigungen per Web-Push direkt an die installierte App. Der Inhalt ist
/// Ende-zu-Ende verschlüsselt, Google/Mozilla/Apple leiten ihn nur weiter.
/// </summary>
public class WebPushService(
    HttpClient httpClient, IOptions<WebPushOptions> options, AppDbContext dbContext, ILogger<WebPushService> logger)
{
    private static readonly TimeSpan TimeToLive = TimeSpan.FromHours(12);

    public bool IsConfigured => options.Value.IsConfigured;

    /// <returns>Anzahl der Geräte, deren Push-Dienst die Nachricht angenommen hat.</returns>
    public async Task<int> SendAsync(
        IReadOnlyCollection<PushDevice> devices, AppNotification notification, CancellationToken ct = default)
    {
        if (!IsConfigured || devices.Count == 0)
        {
            return 0;
        }

        using var authentication = new VapidAuthentication(options.Value.PublicKey, options.Value.PrivateKey)
        {
            Subject = options.Value.Subject,
        };
        var client = new PushServiceClient(httpClient) { DefaultAuthentication = authentication };
        var content = notification.ToServiceWorkerJson();
        var delivered = 0;

        foreach (var device in devices.Where(device => options.Value.IsAllowedEndpoint(device.Endpoint)))
        {
            var subscription = new PushSubscription { Endpoint = device.Endpoint };
            subscription.SetKey(PushEncryptionKeyName.P256DH, device.P256dh);
            subscription.SetKey(PushEncryptionKeyName.Auth, device.Auth);
            var message = new PushMessage(content)
            {
                TimeToLive = (int)TimeToLive.TotalSeconds,
                Urgency = notification.IsUrgent ? PushMessageUrgency.High : PushMessageUrgency.Normal,
            };

            try
            {
                await client.RequestPushMessageDeliveryAsync(subscription, message, ct);
                delivered++;
            }
            catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                logger.LogInformation("Web-Push: Abo {DeviceId} ist abgelaufen und wird entfernt.", device.Id);
                await dbContext.PushDevices.Where(entity => entity.Id == device.Id).ExecuteDeleteAsync(ct);
            }
            catch (PushServiceClientException ex)
            {
                logger.LogWarning(
                    "Web-Push an Gerät {DeviceId} abgelehnt ({Status}): {Body}", device.Id, (int)ex.StatusCode, ex.Body);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Web-Push an Gerät {DeviceId} fehlgeschlagen.", device.Id);
            }
        }

        return delivered;
    }
}
