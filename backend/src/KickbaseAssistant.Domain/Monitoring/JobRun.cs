namespace KickbaseAssistant.Domain.Monitoring;

public enum JobOutcome
{
    Succeeded,

    /// <summary>Durchgelaufen, aber mit Warnungen oder Fehlern im Log, z. B. eine Liga nicht geladen.</summary>
    Warning,

    /// <summary>Mit einer Ausnahme abgebrochen.</summary>
    Failed,
}

/// <summary>
/// Ein Lauf eines Worker-Jobs für den Admin-Bereich. Jobs, die alle paar Sekunden oder Minuten laufen,
/// bekommen je Stunde und Ergebnis nur eine Zeile (<see cref="RunCount"/> &gt; 1), sonst schriebe
/// LiveMatchJob allein 17.000 Zeilen am Tag.
/// </summary>
public class JobRun
{
    public const int MaxMessageLength = 1000;

    /// <summary>Vom Worker vergeben, damit er eine Zeile später ergänzen kann, ohne sie vorher zu lesen.</summary>
    public Guid Id { get; set; }

    public required string JobName { get; set; }
    public JobOutcome Outcome { get; set; }

    /// <summary>Beginn des ersten Laufs dieser Zeile.</summary>
    public DateTimeOffset StartedAt { get; set; }

    /// <summary>Beginn des letzten Laufs dieser Zeile; gleich <see cref="StartedAt"/>, wenn es nur einer war.</summary>
    public DateTimeOffset LastStartedAt { get; set; }

    public int RunCount { get; set; } = 1;

    /// <summary>Dauer des letzten Laufs.</summary>
    public int DurationMs { get; set; }

    public int MaxDurationMs { get; set; }

    /// <summary>Warnungen oder Fehler des Laufs, sonst seine letzte Meldung aus dem Log.</summary>
    public string? Message { get; set; }
}
