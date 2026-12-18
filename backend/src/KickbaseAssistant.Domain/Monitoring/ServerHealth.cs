namespace KickbaseAssistant.Domain.Monitoring;

public enum ServerLevel
{
    Ok,
    Warning,
    Critical,
}

/// <summary>Ab wann die Auslastung des Servers auffallen soll, jeweils in Prozent.</summary>
public static class ServerHealth
{
    /// <param name="percent">Mittel der letzten Minuten - eine kurze Spitze ist kein Problem.</param>
    public static ServerLevel Cpu(double percent) => Level(percent, warning: 75, critical: 90);

    public static ServerLevel Memory(long used, long total) => Level(Percent(used, total), warning: 85, critical: 95);

    public static ServerLevel Disk(long used, long total) => Level(Percent(used, total), warning: 80, critical: 90);

    private static double Percent(long used, long total) => total <= 0 ? 0 : 100.0 * used / total;

    private static ServerLevel Level(double percent, double warning, double critical) =>
        percent >= critical ? ServerLevel.Critical : percent >= warning ? ServerLevel.Warning : ServerLevel.Ok;
}
