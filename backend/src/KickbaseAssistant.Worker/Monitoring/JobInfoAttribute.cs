namespace KickbaseAssistant.Worker.Monitoring;

/// <summary>
/// Wie ein Job im Admin-Bereich heißt und was er tut. Wann er läuft, steht als Beschreibung am
/// Trigger in Program.cs.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class JobInfoAttribute(string label, string description) : Attribute
{
    public string Label => label;
    public string Description => description;
}
