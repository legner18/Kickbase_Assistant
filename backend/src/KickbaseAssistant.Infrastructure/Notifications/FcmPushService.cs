using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>Schickt Benachrichtigungen über Firebase Cloud Messaging an die Android-App.</summary>
public class FcmPushService(
    IOptions<FcmOptions> options, AppDbContext dbContext, TimeProvider timeProvider, ILogger<FcmPushService> logger)
{
    /// <summary>Android-Benachrichtigungskanäle; die App legt sie beim Start mit diesen Ids an.</summary>
    public const string AlertsChannelId = "alerts";
    public const string QuietChannelId = "quiet";

    private static readonly TimeSpan TimeToLive = TimeSpan.FromHours(12);
    private static readonly Lock InitLock = new();
    private static FirebaseMessaging? messaging;

    public bool IsConfigured => options.Value.IsConfigured;

    /// <param name="respectQuietHours">false nur für den Test-Push, der soll immer hörbar ankommen.</param>
    /// <returns>Anzahl der Geräte, bei denen Firebase die Nachricht angenommen hat.</returns>
    public async Task<int> SendAsync(
        IReadOnlyCollection<PushDevice> devices,
        AppNotification notification,
        CancellationToken ct = default,
        bool respectQuietHours = true)
    {
        var targets = devices.Where(device => device.Channel == PushChannel.Fcm).ToList();
        if (!IsConfigured || targets.Count == 0)
        {
            return 0;
        }

        var client = GetMessaging();
        var now = timeProvider.GetUtcNow();
        var delivered = 0;

        foreach (var device in targets)
        {
            var message = BuildMessage(device.Endpoint, notification.ForDevice(device, now, respectQuietHours));
            try
            {
                await client.SendAsync(message, ct);
                delivered++;
            }
            catch (FirebaseMessagingException ex)
                when (ex.MessagingErrorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.SenderIdMismatch)
            {
                logger.LogInformation("FCM: Token von Gerät {DeviceId} ist ungültig und wird entfernt.", device.Id);
                await dbContext.PushDevices.Where(entity => entity.Id == device.Id).ExecuteDeleteAsync(ct);
            }
            catch (FirebaseMessagingException ex)
            {
                logger.LogWarning("FCM an Gerät {DeviceId} abgelehnt ({Code}): {Message}", device.Id, ex.MessagingErrorCode, ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "FCM an Gerät {DeviceId} fehlgeschlagen.", device.Id);
            }
        }

        return delivered;
    }

    /// <summary>
    /// Notification-Nachricht: Android zeigt sie selbst an, auch wenn die App geschlossen ist.
    /// "url" sagt der App, welche Seite ein Tippen öffnet.
    /// </summary>
    public static Message BuildMessage(string token, AppNotification notification) => new()
    {
        Token = token,
        Notification = new Notification { Title = notification.Title, Body = notification.Body },
        Data = new Dictionary<string, string> { ["url"] = notification.Url },
        Android = new AndroidConfig
        {
            Priority = notification.IsUrgent ? Priority.High : Priority.Normal,
            TimeToLive = TimeToLive,
            Notification = new AndroidNotification
            {
                ChannelId = notification.Silent ? QuietChannelId : AlertsChannelId,
                Tag = notification.Tag,
                Color = "#D93B00",
            },
        },
    };

    private FirebaseMessaging GetMessaging()
    {
        lock (InitLock)
        {
            if (messaging is not null)
            {
                return messaging;
            }

            var settings = options.Value;
            var credential = string.IsNullOrWhiteSpace(settings.CredentialsJson)
                ? CredentialFactory.FromFile<ServiceAccountCredential>(settings.CredentialsPath).ToGoogleCredential()
                : CredentialFactory.FromJson<ServiceAccountCredential>(settings.CredentialsJson).ToGoogleCredential();
            var app = FirebaseApp.DefaultInstance ?? FirebaseApp.Create(new AppOptions { Credential = credential });
            messaging = FirebaseMessaging.GetMessaging(app);
            return messaging;
        }
    }
}
