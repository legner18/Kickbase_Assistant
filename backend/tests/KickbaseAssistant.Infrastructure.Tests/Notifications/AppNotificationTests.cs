using System.Text.Json;
using KickbaseAssistant.Infrastructure.Notifications;

namespace KickbaseAssistant.Infrastructure.Tests.Notifications;

public class AppNotificationTests
{
    private static JsonElement Notification(AppNotification notification) =>
        JsonDocument.Parse(notification.ToServiceWorkerJson()).RootElement.GetProperty("notification");

    [Fact]
    public void Silent_IsSentToTheServiceWorker()
    {
        var json = Notification(new AppNotification("Titel", "Text", "kader", Silent: true));

        Assert.True(json.GetProperty("silent").GetBoolean());
    }

    [Fact]
    public void NotSilent_LeavesTheFlagOut()
    {
        var json = Notification(new AppNotification("Titel", "Text", "kader"));

        Assert.False(json.TryGetProperty("silent", out _));
        Assert.Equal("navigateLastFocusedOrOpen", json.GetProperty("data").GetProperty("onActionClick").GetProperty("default").GetProperty("operation").GetString());
    }
}
