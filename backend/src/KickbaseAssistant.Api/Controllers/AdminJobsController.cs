using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Api.Realtime;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Was der Worker tut und wie es Kickbase geht. Nur für Admins. Die Zahlen schreibt der Worker selbst
/// in die Datenbank (MonitoringWriter), hier werden sie nur gelesen.
/// </summary>
[ApiController]
[Route("api/admin/jobs")]
[Authorize(Policy = SessionAuthDefaults.AdminPolicy)]
public class AdminJobsController(AppDbContext dbContext, LiveWorkerStatusStore liveWorkerStatusStore, TimeProvider timeProvider)
    : ControllerBase
{
    private const int HoursShown = 24;
    private const int MaxRuns = 100;

    public enum WorkerState
    {
        Running,

        /// <summary>Kein Lebenszeichen mehr: abgestürzt, gestoppt oder ohne Datenbank.</summary>
        Silent,

        /// <summary>Es kam noch nie ein Lebenszeichen.</summary>
        Unknown,
    }

    public enum JobState
    {
        Ok,
        Warning,
        Failed,
        Running,
        Never,
    }

    public record WorkerInfo(WorkerState State, DateTimeOffset? StartedAt, DateTimeOffset? LastSeenAt);

    public record KickbaseHour(DateTimeOffset Hour, int Calls, int Failed, int Blocked);

    public record KickbaseInfo(
        KickbaseState State, DateTimeOffset? LastSuccessAt, DateTimeOffset? LastProblemAt, string? LastProblem,
        DateTimeOffset? LivePausedUntil, IReadOnlyList<KickbaseHour> Hours);

    public record JobInfo(
        string Name, string Label, string Description, string Schedule, JobState State,
        DateTimeOffset? RunningSince, DateTimeOffset? LastStartedAt, int? LastDurationMs, JobOutcome? LastOutcome, string? LastMessage,
        DateTimeOffset? LastSucceededAt, DateTimeOffset? LastProblemAt, string? LastProblem, DateTimeOffset? NextRunAt);

    public record JobsOverview(WorkerInfo Worker, KickbaseInfo Kickbase, IReadOnlyList<JobInfo> Jobs);

    [HttpGet]
    public async Task<JobsOverview> Get(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var heartbeat = await dbContext.ServiceHeartbeats.AsNoTracking()
            .FirstOrDefaultAsync(service => service.Service == ServiceHeartbeat.Worker, ct);
        var workerAlive = heartbeat?.IsAliveAt(now) == true;
        var statuses = await dbContext.JobStatuses.AsNoTracking().OrderBy(status => status.Label).ToListAsync(ct);

        return new JobsOverview(
            new WorkerInfo(
                heartbeat is null ? WorkerState.Unknown : workerAlive ? WorkerState.Running : WorkerState.Silent,
                heartbeat?.StartedAt, heartbeat?.LastSeenAt),
            await LoadKickbaseAsync(now, ct),
            statuses.Select(status => ToInfo(status, workerAlive)).ToList());
    }

    /// <summary>Die letzten Läufe eines Jobs, neueste zuerst.</summary>
    [HttpGet("{name}/runs")]
    public async Task<IReadOnlyList<JobRun>> Runs(string name, CancellationToken ct) =>
        await dbContext.JobRuns.AsNoTracking()
            .Where(run => run.JobName == name)
            .OrderByDescending(run => run.LastStartedAt)
            .Take(MaxRuns)
            .ToListAsync(ct);

    private async Task<KickbaseInfo> LoadKickbaseAsync(DateTimeOffset now, CancellationToken ct)
    {
        var currentHour = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero);
        var firstHour = currentHour.AddHours(1 - HoursShown);
        var stats = await dbContext.KickbaseCallStats.AsNoTracking().Where(stat => stat.Hour >= firstHour).ToListAsync(ct);
        var byHour = stats.ToLookup(stat => stat.Hour);
        var lastProblem = stats.Where(stat => stat.LastProblemAt is not null).MaxBy(stat => stat.LastProblemAt);
        var pausedUntil = liveWorkerStatusStore.Current?.PausedUntil;

        return new KickbaseInfo(
            KickbaseCallStat.StateOf(stats, now),
            stats.Max(stat => stat.LastSuccessAt),
            lastProblem?.LastProblemAt,
            lastProblem?.LastProblem,
            pausedUntil > now ? pausedUntil : null,
            Enumerable.Range(0, HoursShown)
                .Select(offset => firstHour.AddHours(offset))
                .Select(hour => new KickbaseHour(
                    hour, byHour[hour].Sum(stat => stat.Calls), byHour[hour].Sum(stat => stat.Failed), byHour[hour].Sum(stat => stat.Blocked)))
                .ToList());
    }

    private static JobInfo ToInfo(JobStatus status, bool workerAlive)
    {
        // Endet der Worker mitten in einem Lauf, bleibt RunningSince stehen - dann läuft aber nichts mehr.
        var runningSince = workerAlive ? status.RunningSince : null;
        var state = runningSince is not null ? JobState.Running : status.LastOutcome switch
        {
            JobOutcome.Succeeded => JobState.Ok,
            JobOutcome.Warning => JobState.Warning,
            JobOutcome.Failed => JobState.Failed,
            _ => JobState.Never,
        };
        return new JobInfo(
            status.JobName, status.Label, status.Description, status.Schedule, state,
            runningSince, status.LastStartedAt, status.LastDurationMs, status.LastOutcome, status.LastMessage,
            status.LastSucceededAt, status.LastProblemAt, status.LastProblem, workerAlive ? status.NextRunAt : null);
    }
}
