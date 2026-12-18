using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <param name="Name">"Worker" oder "Api", steht bei den gezählten Kickbase-Aufrufen dabei.</param>
public record MonitoringSource(string Name);

/// <summary>
/// Speichert alle 15 Sekunden, was <see cref="JobMonitor"/> (nur im Worker) und
/// <see cref="KickbaseCallCounter"/> gesammelt haben, und räumt alte Zeilen weg. Im Worker ist das
/// zugleich sein Lebenszeichen. Muss vor Quartz registriert sein: Dienste enden in umgekehrter
/// Reihenfolge, so kommen auch die Läufe noch in die Datenbank, die beim Beenden fertig werden.
/// </summary>
public sealed class MonitoringWriter(
    IServiceScopeFactory scopeFactory,
    MonitoringSource source,
    KickbaseCallCounter callCounter,
    TimeProvider timeProvider,
    ILogger<MonitoringWriter> logger,
    JobMonitor? jobMonitor = null) : BackgroundService
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(14);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(6);

    private readonly DateTimeOffset _startedAt = timeProvider.GetUtcNow();
    private DateTimeOffset? _cleanedUpAt;
    private bool _previousStateLoaded;
    private bool _failing;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await FlushAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Der Dienst wird beendet; den letzten Stand speichert StopAsync.
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushAsync(cancellationToken);
    }

    internal async Task FlushAsync(CancellationToken ct)
    {
        var calls = callCounter.TakeChanges();
        JobChanges? jobs = null;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (jobMonitor is { IsRegistered: true })
            {
                await LoadPreviousStateAsync(dbContext, jobMonitor, ct);
                jobs = jobMonitor.TakeChanges();
                await SaveJobsAsync(dbContext, jobs, ct);
                await SaveHeartbeatAsync(dbContext, ct);
            }

            await SaveCallsAsync(dbContext, calls, ct);
            await dbContext.SaveChangesAsync(ct);
            _failing = false;
            await CleanUpAsync(dbContext, ct);
        }
        catch (Exception ex)
        {
            callCounter.PutBack(calls);
            if (jobs is not null)
            {
                jobMonitor!.PutBack(jobs);
            }

            if (!_failing && !ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Monitoring-Daten konnten nicht gespeichert werden - wird alle 15 Sekunden neu versucht.");
            }

            _failing = true;
        }
    }

    private async Task LoadPreviousStateAsync(AppDbContext dbContext, JobMonitor monitor, CancellationToken ct)
    {
        if (_previousStateLoaded)
        {
            return;
        }

        var names = monitor.JobNames;
        monitor.Restore(await dbContext.JobStatuses.AsNoTracking().ToListAsync(ct));
        await dbContext.JobStatuses.Where(status => !names.Contains(status.JobName)).ExecuteDeleteAsync(ct);
        _previousStateLoaded = true;
    }

    private static async Task SaveJobsAsync(AppDbContext dbContext, JobChanges changes, CancellationToken ct)
    {
        var names = changes.Statuses.Select(status => status.JobName).ToList();
        var savedStatuses = await dbContext.JobStatuses.Where(status => names.Contains(status.JobName))
            .ToDictionaryAsync(status => status.JobName, ct);
        foreach (var status in changes.Statuses)
        {
            AddOrUpdate(dbContext, savedStatuses.GetValueOrDefault(status.JobName), status);
        }

        var ids = changes.Runs.Select(run => run.Id).ToList();
        var savedRuns = await dbContext.JobRuns.Where(run => ids.Contains(run.Id)).ToDictionaryAsync(run => run.Id, ct);
        foreach (var run in changes.Runs)
        {
            AddOrUpdate(dbContext, savedRuns.GetValueOrDefault(run.Id), run);
        }
    }

    private async Task SaveHeartbeatAsync(AppDbContext dbContext, CancellationToken ct)
    {
        var heartbeat = new ServiceHeartbeat { Service = source.Name, StartedAt = _startedAt, LastSeenAt = timeProvider.GetUtcNow() };
        AddOrUpdate(dbContext, await dbContext.ServiceHeartbeats.FindAsync([source.Name], ct), heartbeat);
    }

    private async Task SaveCallsAsync(AppDbContext dbContext, IReadOnlyList<KickbaseCallStat> changes, CancellationToken ct)
    {
        foreach (var change in changes)
        {
            var stat = await dbContext.KickbaseCallStats.FindAsync([change.Hour, source.Name], ct);
            if (stat is null)
            {
                stat = new KickbaseCallStat { Source = source.Name, Hour = change.Hour };
                dbContext.KickbaseCallStats.Add(stat);
            }

            KickbaseCallCounter.AddTo(stat, change);
        }
    }

    private async Task CleanUpAsync(AppDbContext dbContext, CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        if (now - _cleanedUpAt < CleanupInterval)
        {
            return;
        }

        _cleanedUpAt = now;
        var cutoff = now - Retention;
        await dbContext.JobRuns.Where(run => run.LastStartedAt < cutoff).ExecuteDeleteAsync(ct);
        await dbContext.KickbaseCallStats.Where(stat => stat.Hour < cutoff).ExecuteDeleteAsync(ct);
        await dbContext.ServerSamples.Where(sample => sample.Minute < cutoff).ExecuteDeleteAsync(ct);
    }

    private static void AddOrUpdate<T>(AppDbContext dbContext, T? saved, T current) where T : class
    {
        if (saved is null)
        {
            dbContext.Add(current);
        }
        else
        {
            dbContext.Entry(saved).CurrentValues.SetValues(current);
        }
    }
}
