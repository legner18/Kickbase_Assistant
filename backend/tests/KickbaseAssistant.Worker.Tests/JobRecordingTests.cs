using System.Reflection;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure;
using KickbaseAssistant.Infrastructure.Monitoring;
using KickbaseAssistant.Worker.Jobs;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace KickbaseAssistant.Worker.Tests;

[Collection(QuartzCollection.Name)]
public class JobRecordingTests
{
    private static readonly IReadOnlyList<Type> Jobs = typeof(LiveMatchJob).Assembly.GetTypes()
        .Where(type => type is { IsAbstract: false, IsPublic: true } && typeof(IJob).IsAssignableFrom(type))
        .ToList();

    [Fact]
    public void EveryJob_SaysWhatItDoes()
    {
        Assert.True(Jobs.Count >= 19);
        Assert.All(Jobs, job => Assert.NotNull(job.GetCustomAttribute<JobInfoAttribute>()));
    }

    /// <summary>Ein vergessener Dienst fiele sonst erst beim ersten Lauf auf dem Server auf.</summary>
    [Fact]
    public async Task EveryJob_GetsTheServicesItNeeds()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = "Host=wird-nie-geoeffnet" })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKickbaseAssistantDatabase(configuration);
        services.AddKickbaseAssistantKickbaseClient(configuration);
        services.AddKickbaseAssistantLigaInsider(configuration);
        services.AddKickbaseAssistantWebPush(configuration);
        services.AddKickbaseAssistantRealtime(configuration);
        services.AddKickbaseAssistantOdds(configuration);
        services.AddKickbaseAssistantCups();
        services.AddKickbaseAssistantJobServices();
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        Assert.All(Jobs, job => Assert.NotNull(ActivatorUtilities.CreateInstance(scope.ServiceProvider, job)));
    }

    /// <summary>Mit echtem Quartz: Log-Meldungen landen beim richtigen Lauf und der Scope wird aufgeräumt.</summary>
    [Fact]
    public async Task QuartzRun_IsRecordedWithItsWarnings_AndItsScopeIsDisposed()
    {
        var resource = new ScopeProbe();
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<JobMonitor>();
        services.AddSingleton<ILoggerProvider, JobLogProvider>();
        services.AddLogging();
        services.AddSingleton(resource);
        services.AddScoped<ScopedResource>();
        services.AddQuartz(quartz =>
        {
            quartz.SchedulerName = nameof(JobRecordingTests);
            quartz.UseJobFactory<RecordingJobFactory>();
            quartz.AddJob<WarningJob>(job => job.WithIdentity(nameof(WarningJob)));
            quartz.AddTrigger(trigger => trigger.ForJob(nameof(WarningJob)).WithIdentity("oft").WithDescription("jede Minute")
                .WithSimpleSchedule(schedule => schedule.WithIntervalInMinutes(1).RepeatForever()).StartNow());
            quartz.AddTrigger(trigger => trigger.ForJob(nameof(WarningJob)).WithIdentity("abends").WithDescription("22:30 Uhr")
                .WithCronSchedule("0 30 22 * * ?"));
        });
        await using var provider = services.BuildServiceProvider();
        var monitor = provider.GetRequiredService<JobMonitor>();
        var scheduler = await QuartzCollection.GetSchedulerAsync(provider);
        monitor.Register(await JobSchedule.ReadAsync(scheduler, CancellationToken.None));

        await scheduler.Start();
        await resource.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await scheduler.Shutdown(waitForJobsToComplete: true);

        var changes = monitor.TakeChanges();
        var status = Assert.Single(changes.Statuses);
        Assert.Equal(("Testlauf", "Nur im Test", "oft, abends"),
            (status.Label, status.Description, status.Schedule.Replace("jede Minute", "oft").Replace("22:30 Uhr", "abends")));
        Assert.Equal((JobOutcome.Warning, "Liga fehlt"), (status.LastOutcome, status.LastMessage));
        Assert.NotNull(status.NextRunAt);
        Assert.Equal(JobOutcome.Warning, Assert.Single(changes.Runs).Outcome);
    }

    [JobInfo("Testlauf", "Nur im Test")]
    private sealed class WarningJob(ScopedResource resource, ILogger<WarningJob> logger) : IJob
    {
        public async Task Execute(IJobExecutionContext context)
        {
            await Task.Yield();
            Assert.NotNull(resource);
            logger.LogWarning("Liga fehlt");
        }
    }

    private sealed class ScopeProbe
    {
        public TaskCompletionSource Disposed { get; } = new();
    }

    private sealed class ScopedResource(ScopeProbe probe) : IDisposable
    {
        public void Dispose() => probe.Disposed.TrySetResult();
    }
}
