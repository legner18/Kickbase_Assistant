namespace KickbaseAssistant.Domain.Monitoring;

public enum KickbaseState
{
    /// <summary>Noch keine Aufrufe festgehalten.</summary>
    Unknown,
    Ok,
    Failing,
    Blocked,
}

/// <summary>
/// Aufrufe bei Kickbase je Stunde und Programm (Worker, Api). <see cref="Failed"/> und
/// <see cref="Blocked"/> sind Teil von <see cref="Calls"/> und überschneiden sich nicht.
/// </summary>
public class KickbaseCallStat
{
    public const int MaxProblemLength = 300;

    /// <summary>LiveMatchJob pausiert so lange, wenn Kickbase blockt - bis dahin gilt die Sperre als aktuell.</summary>
    private static readonly TimeSpan BlockedFor = TimeSpan.FromMinutes(10);

    public required string Source { get; set; }

    /// <summary>Beginn der Stunde (UTC).</summary>
    public DateTimeOffset Hour { get; set; }

    public int Calls { get; set; }
    public int Failed { get; set; }

    /// <summary>Abgewiesen wegen zu vieler Anfragen (HTTP 429 oder 403).</summary>
    public int Blocked { get; set; }

    public DateTimeOffset? LastSuccessAt { get; set; }
    public DateTimeOffset? LastFailedAt { get; set; }
    public DateTimeOffset? LastBlockedAt { get; set; }

    /// <summary>Text zum jüngeren von <see cref="LastFailedAt"/> und <see cref="LastBlockedAt"/>.</summary>
    public string? LastProblem { get; set; }

    public DateTimeOffset? LastProblemAt => Latest(LastFailedAt, LastBlockedAt);

    /// <summary>Wie es Kickbase gerade geht: entscheidend ist, was zuletzt passiert ist.</summary>
    public static KickbaseState StateOf(IReadOnlyCollection<KickbaseCallStat> stats, DateTimeOffset now)
    {
        var success = stats.Max(stat => stat.LastSuccessAt);
        var failed = stats.Max(stat => stat.LastFailedAt);
        var blocked = stats.Max(stat => stat.LastBlockedAt);
        if (success is null && failed is null && blocked is null)
        {
            return KickbaseState.Unknown;
        }

        if (blocked is not null && (success is null || blocked > success || now - blocked < BlockedFor))
        {
            return KickbaseState.Blocked;
        }

        return failed is not null && (success is null || failed > success) ? KickbaseState.Failing : KickbaseState.Ok;
    }

    private static DateTimeOffset? Latest(DateTimeOffset? a, DateTimeOffset? b) => a is null || b > a ? b : a;
}
