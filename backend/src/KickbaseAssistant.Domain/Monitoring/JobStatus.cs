namespace KickbaseAssistant.Domain.Monitoring;

/// <summary>Aktueller Stand eines Worker-Jobs: eine Zeile je Job, vom Worker laufend überschrieben.</summary>
public class JobStatus
{
    /// <summary>Klassenname des Jobs, z. B. "LiveMatchJob".</summary>
    public required string JobName { get; set; }

    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Zeitplan in Worten, wie er in Program.cs beim Trigger steht.</summary>
    public string Schedule { get; set; } = string.Empty;

    /// <summary>Gesetzt, solange der Job gerade läuft.</summary>
    public DateTimeOffset? RunningSince { get; set; }

    public DateTimeOffset? LastStartedAt { get; set; }
    public int? LastDurationMs { get; set; }
    public JobOutcome? LastOutcome { get; set; }
    public string? LastMessage { get; set; }

    /// <summary>Letzter Lauf ganz ohne Warnung.</summary>
    public DateTimeOffset? LastSucceededAt { get; set; }

    /// <summary>Letzter Lauf mit Warnung oder Abbruch; bleibt stehen, auch wenn es danach wieder klappt.</summary>
    public DateTimeOffset? LastProblemAt { get; set; }
    public string? LastProblem { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }
}
