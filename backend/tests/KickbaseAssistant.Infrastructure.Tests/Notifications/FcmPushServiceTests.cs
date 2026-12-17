using FirebaseAdmin.Messaging;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Notifications;

namespace KickbaseAssistant.Infrastructure.Tests.Notifications;

public class FcmPushServiceTests
{
    [Fact]
    public void BuildMessage_Normal_UsesAlertsChannelWithHighPriority()
    {
        var message = FcmPushService.BuildMessage("token-1", new AppNotification("Titel", "Text", "kader", Tag: "t1"));

        Assert.Equal("token-1", message.Token);
        Assert.Equal("Titel", message.Notification.Title);
        Assert.Equal("Text", message.Notification.Body);
        Assert.Equal("kader", message.Data["url"]);
        Assert.Equal(Priority.High, message.Android.Priority);
        Assert.Equal(FcmPushService.AlertsChannelId, message.Android.Notification.ChannelId);
        Assert.Equal("t1", message.Android.Notification.Tag);
    }

    [Fact]
    public void BuildMessage_DuringQuietHours_UsesQuietChannelWithNormalPriority()
    {
        var device = new PushDevice
        {
            UserId = "u1",
            Channel = PushChannel.Fcm,
            Endpoint = "token-1",
            P256dh = string.Empty,
            Auth = string.Empty,
            QuietHoursEnabled = true,
            QuietFromHour = 23,
            QuietToHour = 7,
        };
        var night = DateTimeOffset.Parse("2026-12-18T01:00:00Z"); // 02:00 deutscher Zeit

        var notification = new AppNotification("Titel", "Text").ForDevice(device, night);
        var message = FcmPushService.BuildMessage(device.Endpoint, notification);

        Assert.Equal(Priority.Normal, message.Android.Priority);
        Assert.Equal(FcmPushService.QuietChannelId, message.Android.Notification.ChannelId);
    }

    [Fact]
    public void ForDevice_TestPushIgnoresQuietHours()
    {
        var device = new PushDevice
        {
            UserId = "u1",
            Endpoint = "x",
            P256dh = string.Empty,
            Auth = string.Empty,
            QuietHoursEnabled = true,
            QuietFromHour = 0,
            QuietToHour = 23,
        };

        var notification = new AppNotification("Titel", "Text").ForDevice(
            device, DateTimeOffset.Parse("2026-12-17T10:00:00Z"), respectQuietHours: false);

        Assert.False(notification.Silent);
        Assert.True(notification.IsUrgent);
    }
}
