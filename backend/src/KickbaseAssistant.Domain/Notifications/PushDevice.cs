namespace KickbaseAssistant.Domain.Notifications;

public enum NewsPushScope
{
    All,
    Squad,
    Off,
}

/// <summary>Ein Browser bzw. eine installierte App mit aktivem Web-Push-Abo.</summary>
public class PushDevice
{
    public long Id { get; set; }
    public required string Endpoint { get; set; }
    public required string P256dh { get; set; }
    public required string Auth { get; set; }
    public NewsPushScope NewsScope { get; set; } = NewsPushScope.All;
    public bool AlertsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
}
