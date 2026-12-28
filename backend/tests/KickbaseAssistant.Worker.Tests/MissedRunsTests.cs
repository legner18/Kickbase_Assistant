using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.Extensions.DependencyInjection;
using Quartz;

namespace KickbaseAssistant.Worker.Tests;

[Collection(QuartzCollection.Name)]
public class MissedRunsTests(WorkerDatabase database) : IClassFixture<WorkerDatabase>
{
    // 28. Dezember, 22:35 Uhr in Deutschland.
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 21, 35, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Germany = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void MissedRuns_AreCaughtUpInTheirOrder()
    {
        var plan = MissedRuns.Plan(
            [Job("Kader", MissedRun.SameDay, "0 30 22 * * ?"), Job("Markt", MissedRun.SameDay, "0 0 8-22/2 * * ?"), Job("Neu", MissedRun.SameDay, "0 0 9 * * ?")],
            new Dictionary<string, DateTimeOffset> { ["Kader"] = Now.AddDays(-1), ["Markt"] = Now.AddHours(-2.5) },
            Now);

        Assert.Equal(
            [new CatchUpRun("Neu", At(8), Now.AddMinutes(1)), new CatchUpRun("Markt", At(21), Now.AddMinutes(2)), new CatchUpRun("Kader", At(21, 30), Now.AddMinutes(3))],
            plan);
    }

    [Fact]
    public void RunsThatHappened_AreNotRepeated()
    {
        var jobs = new[] { Job("Markt", MissedRun.SameDay, "0 0 8-22/2 * * ?", "0 50 22 * * ?"), Job("Live", MissedRun.Skip, "0 0/2 * * * ?") };

        Assert.Empty(MissedRuns.Plan(jobs, new Dictionary<string, DateTimeOffset> { ["Markt"] = At(21).AddMilliseconds(40) }, Now));
    }

    /// <summary>Der Worker kommt um 1:30 Uhr deutscher Zeit wieder: In UTC hat gerade ein neuer Tag begonnen.</summary>
    [Fact]
    public void TheNextDay_OnlyJobsWithoutADateAreCaughtUp()
    {
        var plan = MissedRuns.Plan(
            [Job("Kader", MissedRun.SameDay, "0 30 22 * * ?"), Job("Punkte", MissedRun.NextDay, "0 20 23 * * ?")],
            new Dictionary<string, DateTimeOffset>(),
            Now.AddHours(3));

        Assert.Equal(new CatchUpRun("Punkte", At(22, 20), Now.AddHours(3).AddMinutes(1)), Assert.Single(plan));
    }

    [DatabaseFact]
    public async Task Scheduling_ReadsJobsFromQuartzAndRunsFromTheDatabase()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddQuartz(quartz =>
        {
            quartz.SchedulerName = nameof(MissedRunsTests);
            Add<NightJob>(quartz, "0 20 23 * * ?");
            Add<DoneJob>(quartz, "0 20 23 * * ?");
            Add<FrequentJob>(quartz, "0 0/2 * * * ?");
        });
        await using var provider = services.BuildServiceProvider();
        var scheduler = await QuartzCollection.GetSchedulerAsync(provider);
        await using var dbContext = database.CreateDbContext();
        await dbContext.Database.BeginTransactionAsync();
        dbContext.JobRuns.AddRange(Run(nameof(DoneJob), At(22, 20)), Run(nameof(NightJob), At(22, 20).AddDays(-1)));
        await dbContext.SaveChangesAsync();
        var now = At(22, 40);

        var plan = await MissedRuns.ScheduleAsync(scheduler, dbContext, now, default);

        Assert.Equal(new CatchUpRun(nameof(NightJob), At(22, 20), now.AddMinutes(1)), Assert.Single(plan));
        var triggers = await scheduler.GetTriggersOfJob(new JobKey(nameof(NightJob)));
        Assert.Contains(triggers, trigger => trigger is ISimpleTrigger && trigger.StartTimeUtc == now.AddMinutes(1));
        await scheduler.Shutdown();

        static void Add<T>(IServiceCollectionQuartzConfigurator quartz, string cron) where T : IJob
        {
            quartz.AddJob<T>(job => job.WithIdentity(typeof(T).Name));
            quartz.AddTrigger(trigger => trigger.ForJob(typeof(T).Name).WithIdentity(typeof(T).Name).WithCronSchedule(cron, x => x.InTimeZone(Germany)));
        }

        static JobRun Run(string job, DateTimeOffset at) => new() { Id = Guid.NewGuid(), JobName = job, StartedAt = at, LastStartedAt = at };
    }

    private static DateTimeOffset At(int utcHour, int minute = 0) => new(2026, 12, 28, utcHour, minute, 0, TimeSpan.Zero);

    private static CatchUpJob Job(string name, MissedRun missedRun, params string[] schedules) =>
        new(name, missedRun, [.. schedules.Select(schedule => new CronExpression(schedule) { TimeZone = Germany })]);

    [JobInfo("Nachts", "Nur im Test", MissedRun = MissedRun.NextDay)]
    private sealed class NightJob : EmptyJob;

    [JobInfo("Erledigt", "Nur im Test", MissedRun = MissedRun.NextDay)]
    private sealed class DoneJob : EmptyJob;

    [JobInfo("Oft", "Nur im Test")]
    private sealed class FrequentJob : EmptyJob;

    private abstract class EmptyJob : IJob
    {
        public Task Execute(IJobExecutionContext context) => Task.CompletedTask;
    }
}
