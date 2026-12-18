using KickbaseAssistant.Domain.Monitoring;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <param name="Grouped">Läuft so oft, dass je Stunde und Ergebnis nur eine Zeile gespeichert wird.</param>
public record MonitoredJob(string Name, string Label, string Description, string Schedule, bool Grouped, DateTimeOffset? NextRunAt);

/// <summary>Änderungen seit dem letzten Speichern.</summary>
public record JobChanges(IReadOnlyList<JobStatus> Statuses, IReadOnlyList<JobRun> Runs);

/// <summary>
/// Merkt sich im Worker, was die Jobs tun: wann sie liefen, wie lange und mit welchem Ergebnis. Die
/// meisten Jobs fangen Fehler je Liga oder Benutzer ab und schreiben sie nur ins Log; deshalb zählen
/// auch die Meldungen während eines Laufs (<see cref="JobLogProvider"/>).
///
/// Alles bleibt hier im Speicher, <see cref="MonitoringWriter"/> speichert die Änderungen alle paar
/// Sekunden - so hält das Festhalten keinen Job auf, auch nicht bei einer gestörten Datenbank.
/// </summary>
public sealed class JobMonitor(TimeProvider timeProvider)
{
    private static readonly AsyncLocal<ActiveRun?> Current = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, JobStatus> _statuses = [];
    private readonly HashSet<string> _changedStatuses = [];
    private readonly HashSet<string> _groupedJobs = [];
    private readonly Dictionary<(string JobName, JobOutcome Outcome), JobRun> _openGroups = [];
    private readonly Dictionary<Guid, JobRun> _unsavedRuns = [];
    private readonly List<ActiveRun> _activeRuns = [];

    /// <summary>Erst danach sind alle Jobs bekannt und der Stand darf gespeichert werden.</summary>
    public bool IsRegistered { get; private set; }

    /// <summary>Alle Jobs mit ihrem Zeitplan, einmal beim Start des Workers.</summary>
    public void Register(IEnumerable<MonitoredJob> jobs)
    {
        lock (_gate)
        {
            foreach (var job in jobs)
            {
                var status = StatusOf(job.Name);
                status.Label = job.Label;
                status.Description = job.Description;
                status.Schedule = job.Schedule;
                status.NextRunAt ??= job.NextRunAt;
                if (job.Grouped)
                {
                    _groupedJobs.Add(job.Name);
                }
            }

            IsRegistered = true;
        }
    }

    public IReadOnlyList<string> JobNames
    {
        get
        {
            lock (_gate)
            {
                return [.. _statuses.Keys];
            }
        }
    }

    /// <summary>Übernimmt den Stand von vor dem Neustart für alles, was seitdem nicht gelaufen ist.</summary>
    public void Restore(IEnumerable<JobStatus> saved)
    {
        lock (_gate)
        {
            foreach (var old in saved)
            {
                if (!_statuses.TryGetValue(old.JobName, out var status))
                {
                    continue;
                }

                if (status.LastOutcome is null)
                {
                    status.LastDurationMs = old.LastDurationMs;
                    status.LastOutcome = old.LastOutcome;
                    status.LastMessage = old.LastMessage;
                }

                status.LastStartedAt ??= old.LastStartedAt;
                status.LastSucceededAt ??= old.LastSucceededAt;
                if (status.LastProblemAt is null)
                {
                    status.LastProblemAt = old.LastProblemAt;
                    status.LastProblem = old.LastProblem;
                }

                _changedStatuses.Add(old.JobName);
            }
        }
    }

    /// <summary>Führt einen Job aus und hält den Lauf fest. Ausnahmen gehen unverändert weiter.</summary>
    public async Task RunAsync(string jobName, DateTimeOffset? nextRunAt, Func<Task> execute, CancellationToken ct)
    {
        var run = Begin(jobName, nextRunAt);
        Current.Value = run;
        try
        {
            await execute();
            Finish(run, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Der Worker wird beendet - das ist kein Fehler des Jobs.
            Cancel(run);
            throw;
        }
        catch (Exception ex)
        {
            Finish(run, ex);
            throw;
        }
        finally
        {
            Current.Value = null;
        }
    }

    /// <summary>Meldung aus dem Log; zählt nur, wenn sie aus einem laufenden Job kommt.</summary>
    internal static void Report(LogLevel level, string message, Exception? exception) =>
        Current.Value?.Add(level, message, exception);

    public JobChanges TakeChanges()
    {
        lock (_gate)
        {
            var changes = new JobChanges(
                [.. _changedStatuses.Select(name => Copy(_statuses[name]))],
                [.. _unsavedRuns.Values.Select(Copy)]);
            _changedStatuses.Clear();
            _unsavedRuns.Clear();
            return changes;
        }
    }

    /// <summary>Speichern hat nicht geklappt: beim nächsten Mal noch einmal versuchen.</summary>
    public void PutBack(JobChanges changes)
    {
        lock (_gate)
        {
            _changedStatuses.UnionWith(changes.Statuses.Select(status => status.JobName));
            foreach (var run in changes.Runs)
            {
                // Ein inzwischen ergänzter Lauf ist schon wieder vorgemerkt und neuer als diese Kopie.
                _unsavedRuns.TryAdd(run.Id, run);
            }
        }
    }

    private ActiveRun Begin(string jobName, DateTimeOffset? nextRunAt)
    {
        lock (_gate)
        {
            var run = new ActiveRun(jobName, timeProvider.GetUtcNow(), timeProvider.GetTimestamp());
            _activeRuns.Add(run);
            var status = StatusOf(jobName);
            status.RunningSince ??= run.StartedAt;
            status.LastStartedAt = run.StartedAt;
            status.NextRunAt = nextRunAt ?? status.NextRunAt;
            return run;
        }
    }

    private void Cancel(ActiveRun run)
    {
        run.Close();
        lock (_gate)
        {
            End(run);
        }
    }

    private void Finish(ActiveRun run, Exception? exception)
    {
        run.Close();
        var outcome = exception is not null ? JobOutcome.Failed : run.HasProblems ? JobOutcome.Warning : JobOutcome.Succeeded;
        var message = run.Summary(exception);
        var duration = (int)Math.Min(timeProvider.GetElapsedTime(run.Timestamp).TotalMilliseconds, int.MaxValue);

        lock (_gate)
        {
            var status = End(run);
            status.LastStartedAt = run.StartedAt;
            status.LastDurationMs = duration;
            status.LastOutcome = outcome;
            status.LastMessage = message;
            if (outcome == JobOutcome.Succeeded)
            {
                status.LastSucceededAt = run.StartedAt;
            }
            else
            {
                status.LastProblemAt = run.StartedAt;
                status.LastProblem = message;
            }

            Record(run, outcome, message, duration);
        }
    }

    private JobStatus End(ActiveRun run)
    {
        _activeRuns.Remove(run);
        var status = StatusOf(run.JobName);
        // Jobs ohne DisallowConcurrentExecution können sich überlappen: dann läuft noch einer weiter.
        status.RunningSince = _activeRuns.Where(other => other.JobName == run.JobName)
            .Select(other => (DateTimeOffset?)other.StartedAt)
            .Min();
        return status;
    }

    private void Record(ActiveRun run, JobOutcome outcome, string? message, int duration)
    {
        var key = (run.JobName, outcome);
        if (_groupedJobs.Contains(run.JobName)
            && _openGroups.TryGetValue(key, out var group) && HourOf(group.StartedAt) == HourOf(run.StartedAt))
        {
            group.RunCount++;
            group.LastStartedAt = run.StartedAt;
            group.DurationMs = duration;
            group.MaxDurationMs = Math.Max(group.MaxDurationMs, duration);
            group.Message = message ?? group.Message;
            _unsavedRuns[group.Id] = group;
            return;
        }

        var recorded = new JobRun
        {
            Id = Guid.NewGuid(),
            JobName = run.JobName,
            Outcome = outcome,
            StartedAt = run.StartedAt,
            LastStartedAt = run.StartedAt,
            DurationMs = duration,
            MaxDurationMs = duration,
            Message = message,
        };
        _openGroups[key] = recorded;
        _unsavedRuns[recorded.Id] = recorded;
    }

    private JobStatus StatusOf(string jobName)
    {
        if (!_statuses.TryGetValue(jobName, out var status))
        {
            status = new JobStatus { JobName = jobName, Label = jobName };
            _statuses[jobName] = status;
        }

        _changedStatuses.Add(jobName);
        return status;
    }

    private static long HourOf(DateTimeOffset time) => time.UtcTicks / TimeSpan.TicksPerHour;

    private static JobStatus Copy(JobStatus status) => new()
    {
        JobName = status.JobName,
        Label = status.Label,
        Description = status.Description,
        Schedule = status.Schedule,
        RunningSince = status.RunningSince,
        LastStartedAt = status.LastStartedAt,
        LastDurationMs = status.LastDurationMs,
        LastOutcome = status.LastOutcome,
        LastMessage = status.LastMessage,
        LastSucceededAt = status.LastSucceededAt,
        LastProblemAt = status.LastProblemAt,
        LastProblem = status.LastProblem,
        NextRunAt = status.NextRunAt,
    };

    private static JobRun Copy(JobRun run) => new()
    {
        Id = run.Id,
        JobName = run.JobName,
        Outcome = run.Outcome,
        StartedAt = run.StartedAt,
        LastStartedAt = run.LastStartedAt,
        RunCount = run.RunCount,
        DurationMs = run.DurationMs,
        MaxDurationMs = run.MaxDurationMs,
        Message = run.Message,
    };

    /// <summary>Ein gerade laufender Job mit den Meldungen, die er bisher geschrieben hat.</summary>
    private sealed class ActiveRun(string jobName, DateTimeOffset startedAt, long timestamp)
    {
        private const int MaxListedProblems = 5;

        private readonly Lock _gate = new();
        private readonly List<string> _problems = [];
        private int _problemCount;
        private string? _lastInfo;
        private bool _closed;

        public string JobName => jobName;
        public DateTimeOffset StartedAt => startedAt;
        public long Timestamp => timestamp;

        public bool HasProblems
        {
            get
            {
                lock (_gate)
                {
                    return _problemCount > 0;
                }
            }
        }

        public void Add(LogLevel level, string message, Exception? exception)
        {
            lock (_gate)
            {
                // Hintergrundaufgaben, die ein Job angestoßen hat (z. B. die Hub-Verbindung), tragen seinen
                // Kontext weiter und melden sich auch noch, wenn er längst fertig ist.
                if (_closed)
                {
                    return;
                }

                if (level < LogLevel.Warning)
                {
                    _lastInfo = message;
                    return;
                }

                _problemCount++;
                var text = exception is null ? message : $"{message} ({LogText.Describe(exception, JobRun.MaxMessageLength)})";
                if (_problems.Count < MaxListedProblems && !_problems.Contains(text))
                {
                    _problems.Add(text);
                }
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                _closed = true;
            }
        }

        public string? Summary(Exception? exception)
        {
            lock (_gate)
            {
                var lines = new List<string>();
                if (exception is not null)
                {
                    lines.Add($"Abgebrochen: {LogText.Describe(exception, JobRun.MaxMessageLength)}");
                }

                lines.AddRange(_problems);
                if (_problemCount > _problems.Count)
                {
                    lines.Add($"… insgesamt {_problemCount} Warnungen");
                }

                var text = lines.Count > 0 ? string.Join('\n', lines) : _lastInfo;
                return text is null ? null : LogText.Clean(text, JobRun.MaxMessageLength);
            }
        }
    }
}
