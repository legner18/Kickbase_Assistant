namespace KickbaseAssistant.Domain.Monitoring;

/// <summary>
/// Auslastung des Servers in einer Minute, für den Verlauf im Admin-Bereich. Gemessen und geschrieben
/// von der Api (ServerMonitor).
/// </summary>
public class ServerSample
{
    /// <summary>Beginn der Minute (UTC).</summary>
    public DateTimeOffset Minute { get; set; }

    /// <summary>Alle Kerne zusammen, 0 bis 100, gemittelt über die Minute.</summary>
    public double CpuPercent { get; set; }

    /// <summary>Höchster Einzelwert der Minute; kurze Spitzen gehen im Mittel unter.</summary>
    public double CpuPeakPercent { get; set; }

    public long MemoryUsedBytes { get; set; }
    public long MemoryTotalBytes { get; set; }
    public long SwapUsedBytes { get; set; }
    public long DiskUsedBytes { get; set; }
    public long DiskTotalBytes { get; set; }

    /// <summary>In dieser Minute empfangen.</summary>
    public long NetworkReceivedBytes { get; set; }

    /// <summary>In dieser Minute gesendet.</summary>
    public long NetworkSentBytes { get; set; }
}
