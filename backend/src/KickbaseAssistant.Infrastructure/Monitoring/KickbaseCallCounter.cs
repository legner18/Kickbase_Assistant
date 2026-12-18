using KickbaseAssistant.Domain.Monitoring;

namespace KickbaseAssistant.Infrastructure.Monitoring;

public enum KickbaseCallResult
{
    Succeeded,

    /// <summary>Zählt als Aufruf, sagt aber nichts über Kickbase aus, z. B. ein abgelaufener Token.</summary>
    Neutral,
    Failed,
    Blocked,
}

/// <summary>
/// Zählt die Aufrufe bei Kickbase je Stunde. Im Speicher stehen nur die Änderungen seit dem letzten
/// Speichern durch <see cref="MonitoringWriter"/>, der sie auf die Zeile der Stunde addiert.
/// </summary>
public sealed class KickbaseCallCounter(TimeProvider timeProvider)
{
    private readonly Lock _gate = new();
    private Dictionary<DateTimeOffset, KickbaseCallStat> _unsaved = [];

    public void Count(KickbaseCallResult result, string? problem = null)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            var stat = StatOf(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero));
            stat.Calls++;
            switch (result)
            {
                case KickbaseCallResult.Succeeded:
                    stat.LastSuccessAt = now;
                    break;
                case KickbaseCallResult.Failed:
                    stat.Failed++;
                    stat.LastFailedAt = now;
                    stat.LastProblem = Clean(problem);
                    break;
                case KickbaseCallResult.Blocked:
                    stat.Blocked++;
                    stat.LastBlockedAt = now;
                    stat.LastProblem = Clean(problem);
                    break;
            }
        }
    }

    public IReadOnlyList<KickbaseCallStat> TakeChanges()
    {
        lock (_gate)
        {
            var changes = _unsaved.Values.ToList();
            _unsaved = [];
            return changes;
        }
    }

    /// <summary>Speichern hat nicht geklappt: wieder zu dem zählen, was inzwischen dazukam.</summary>
    public void PutBack(IReadOnlyList<KickbaseCallStat> changes)
    {
        lock (_gate)
        {
            foreach (var old in changes)
            {
                var newer = StatOf(old.Hour);
                var merged = new KickbaseCallStat { Source = string.Empty, Hour = old.Hour };
                AddTo(merged, old);
                AddTo(merged, newer);
                _unsaved[old.Hour] = merged;
            }
        }
    }

    /// <summary>Addiert neuere Zahlen auf eine Zeile.</summary>
    internal static void AddTo(KickbaseCallStat target, KickbaseCallStat newer)
    {
        target.Calls += newer.Calls;
        target.Failed += newer.Failed;
        target.Blocked += newer.Blocked;
        target.LastSuccessAt = newer.LastSuccessAt ?? target.LastSuccessAt;
        target.LastFailedAt = newer.LastFailedAt ?? target.LastFailedAt;
        target.LastBlockedAt = newer.LastBlockedAt ?? target.LastBlockedAt;
        target.LastProblem = newer.LastProblem ?? target.LastProblem;
    }

    private KickbaseCallStat StatOf(DateTimeOffset hour)
    {
        if (!_unsaved.TryGetValue(hour, out var stat))
        {
            // Welches Programm zählt, weiß erst der MonitoringWriter.
            stat = new KickbaseCallStat { Source = string.Empty, Hour = hour };
            _unsaved[hour] = stat;
        }

        return stat;
    }

    private static string? Clean(string? problem) =>
        problem is null ? null : LogText.Clean(problem, KickbaseCallStat.MaxProblemLength);
}
