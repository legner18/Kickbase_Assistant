using KickbaseAssistant.Infrastructure.Notifications;

namespace KickbaseAssistant.Infrastructure.Tests.Notifications;

public class WebPushOptionsTests
{
    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com.example.org/abc", false)]
    [InlineData("https://localhost/abc", false)]
    [InlineData("kein-link", false)]
    public void IsAllowedEndpoint_OnlyAcceptsKnownPushServices(string endpoint, bool expected)
    {
        Assert.Equal(expected, new WebPushOptions().IsAllowedEndpoint(endpoint));
    }
}
