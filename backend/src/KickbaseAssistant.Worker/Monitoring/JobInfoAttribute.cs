namespace KickbaseAssistant.Worker.Monitoring;

/// <summary>Was mit einem Lauf geschieht, zu dessen Zeit der Worker aus war (siehe <see cref="MissedRuns"/>).</summary>
public enum MissedRun
{
    /// <summary>Entfällt: Der Job läuft ohnehin bald wieder.</summary>
    Skip,

    /// <summary>Wird am selben Tag nachgeholt. Danach nicht mehr, weil der Job unter dem heutigen Datum schreibt.</summary>
    SameDay,

    /// <summary>Wird bis zu einen Tag später nachgeholt.</summary>
    NextDay,
}

/// <summary>
/// Wie ein Job im Admin-Bereich heißt und was er tut. Wann er läuft, steht als Beschreibung am
/// Trigger in Program.cs.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class JobInfoAttribute(string label, string description) : Attribute
{
    public string Label => label;
    public string Description => description;
    public MissedRun MissedRun { get; init; } = MissedRun.Skip;
}
