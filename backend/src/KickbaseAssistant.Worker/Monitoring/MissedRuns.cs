using System.Reflection;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Quartz;
using Quartz.Impl.Matchers;

namespace KickbaseAssistant.Worker.Monitoring;

/// <param name="Schedules">Zeitpläne des Jobs; manche haben tagsüber und abends verschiedene.</param>
public sealed record CatchUpJob(string Name, MissedRun MissedRun, IReadOnlyList<CronExpression> Schedules);

/// <param name="MissedAt">Wann der Lauf hätte sein sollen.</param>
/// <param name="StartAt">Wann er nachgeholt wird.</param>
public sealed record CatchUpRun(string JobName, DateTimeOffset MissedAt, DateTimeOffset StartAt);

/// <summary>
/// Holt beim Start des Workers nach, was in der Zeit davor ausgefallen ist. Quartz merkt sich seinen
/// Zeitplan nur im Speicher: War der Worker um 23:20 Uhr aus, gäbe es die Spieltagspunkte sonst erst in
/// der nächsten Nacht. Welche Jobs das betrifft, steht an ihrem <see cref="JobInfoAttribute"/>.
/// </summary>
internal static class MissedRuns
{
    private static readonly TimeSpan LookBack = TimeSpan.FromDays(1);

    /// <summary>Erst soll der Worker in Ruhe starten.</summary>
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);

    /// <summary>Die Abend-Jobs bauen aufeinander auf, deshalb nacheinander. Die meisten brauchen nur Sekunden.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(1);

    /// <param name="lastRuns">Beginn des letzten abgeschlossenen Laufs je Job; fehlt er, lief der Job noch nie.</param>
    public static IReadOnlyList<CatchUpRun> Plan(
        IEnumerable<CatchUpJob> jobs, IReadOnlyDictionary<string, DateTimeOffset> lastRuns, DateTimeOffset now)
    {
        var missed = jobs
            .Where(job => job.MissedRun != MissedRun.Skip)
            .Select(job => (Job: job, MissedAt: job.Schedules.Max(schedule => LastTime(schedule, now))))
            .Where(entry => entry.MissedAt is { } missedAt
                && (!lastRuns.TryGetValue(entry.Job.Name, out var lastRun) || lastRun < missedAt))
            .OrderBy(entry => entry.MissedAt);

        var runs = new List<CatchUpRun>();
        foreach (var (job, missedAt) in missed)
        {
            // Die Jobs rechnen "heute" in UTC.
            var startAt = now + FirstDelay + runs.Count * Pause;
            if (job.MissedRun == MissedRun.NextDay || startAt.UtcDateTime.Date == missedAt!.Value.UtcDateTime.Date)
            {
                runs.Add(new CatchUpRun(job.Name, missedAt!.Value, startAt));
            }
        }

        return runs;
    }

    /// <summary>Plant die ausgefallenen Läufe einmalig ein.</summary>
    public static async Task<IReadOnlyList<CatchUpRun>> ScheduleAsync(
        IScheduler scheduler, AppDbContext dbContext, DateTimeOffset now, CancellationToken ct)
    {
        var jobs = await ReadJobsAsync(scheduler, ct);
        var names = jobs.Select(job => job.Name).ToList();
        var since = now - LookBack;
        // Abgebrochene Läufe stehen hier nicht: Wurde der Worker mittendrin beendet, zählt der Lauf als ausgefallen.
        var lastRuns = await dbContext.JobRuns
            .Where(run => names.Contains(run.JobName) && run.LastStartedAt >= since)
            .GroupBy(run => run.JobName)
            .Select(runs => new { JobName = runs.Key, LastStartedAt = runs.Max(run => run.LastStartedAt) })
            .ToDictionaryAsync(run => run.JobName, run => run.LastStartedAt, ct);

        var plan = Plan(jobs, lastRuns, now);
        foreach (var run in plan)
        {
            await scheduler.ScheduleJob(TriggerBuilder.Create().ForJob(run.JobName).StartAt(run.StartAt).Build(), ct);
        }

        return plan;
    }

    private static async Task<IReadOnlyList<CatchUpJob>> ReadJobsAsync(IScheduler scheduler, CancellationToken ct)
    {
        var jobs = new List<CatchUpJob>();
        foreach (var key in await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup(), ct))
        {
            var detail = await scheduler.GetJobDetail(key, ct);
            var missedRun = detail?.JobType.GetCustomAttribute<JobInfoAttribute>()?.MissedRun ?? MissedRun.Skip;
            var schedules = (await scheduler.GetTriggersOfJob(key, ct))
                .OfType<ICronTrigger>()
                .Where(trigger => trigger.CronExpressionString is not null)
                .Select(trigger => new CronExpression(trigger.CronExpressionString!) { TimeZone = trigger.TimeZone })
                .ToList();
            if (missedRun != MissedRun.Skip && schedules.Count > 0)
            {
                jobs.Add(new CatchUpJob(key.Name, missedRun, schedules));
            }
        }

        return jobs;
    }

    /// <summary>Letzter geplanter Zeitpunkt vor <paramref name="now"/>, höchstens einen Tag zurück.</summary>
    private static DateTimeOffset? LastTime(CronExpression schedule, DateTimeOffset now)
    {
        DateTimeOffset? last = null;
        for (var time = schedule.GetTimeAfter(now - LookBack); time is not null && time < now; time = schedule.GetTimeAfter(time.Value))
        {
            last = time;
        }

        return last;
    }
}
