namespace KickbaseAssistant.Domain.Monitoring;

/// <summary>Lebenszeichen eines Dienstes. Bleibt es aus, läuft der Dienst nicht mehr.</summary>
public class ServiceHeartbeat
{
    public const string Worker = "Worker";

    public static readonly TimeSpan SilentAfter = TimeSpan.FromSeconds(90);

    public required string Service { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }

    public bool IsAliveAt(DateTimeOffset now) => now - LastSeenAt <= SilentAfter;
}
