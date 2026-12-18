using System.Reflection;
using KickbaseAssistant.Infrastructure.Monitoring;
using Quartz;
using Quartz.Impl.Matchers;

namespace KickbaseAssistant.Worker.Monitoring;

/// <summary>Liest Bezeichnung und Zeitplan der Jobs aus Quartz.</summary>
internal static class JobSchedule
{
    /// <summary>Öfter laufende Jobs bekommen je Stunde nur eine Zeile, siehe <see cref="MonitoredJob"/>.</summary>
    private static readonly TimeSpan GroupedBelow = TimeSpan.FromMinutes(15);

    public static async Task<IReadOnlyList<MonitoredJob>> ReadAsync(IScheduler scheduler, CancellationToken ct)
    {
        var jobs = new List<MonitoredJob>();
        foreach (var key in await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup(), ct))
        {
            var detail = await scheduler.GetJobDetail(key, ct);
            var info = detail?.JobType.GetCustomAttribute<JobInfoAttribute>();
            var triggers = (await scheduler.GetTriggersOfJob(key, ct)).OrderBy(trigger => trigger.Key.Name.Length).ToList();
            jobs.Add(new MonitoredJob(
                key.Name,
                info?.Label ?? key.Name,
                info?.Description ?? string.Empty,
                string.Join(", ", triggers.Select(trigger => trigger.Description).Where(text => !string.IsNullOrEmpty(text))),
                triggers.Any(RunsOften),
                triggers.Min(trigger => trigger.GetNextFireTimeUtc())));
        }

        return jobs;
    }

    /// <summary>Nächster Lauf über alle Trigger: manche Jobs haben tagsüber und abends verschiedene.</summary>
    public static async Task<DateTimeOffset?> NextRunAsync(IScheduler scheduler, JobKey key, CancellationToken ct) =>
        (await scheduler.GetTriggersOfJob(key, ct)).Min(trigger => trigger.GetNextFireTimeUtc());

    private static bool RunsOften(ITrigger trigger) =>
        trigger.GetNextFireTimeUtc() is { } next && trigger.GetFireTimeAfter(next) - next < GroupedBelow;
}
