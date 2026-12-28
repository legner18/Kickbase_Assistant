using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Monitoring;

public static class JobMonitoring
{
    /// <summary>
    /// Hält Läufe, Lebenszeichen und Kickbase-Aufrufe für den Admin-Bereich fest. Vor
    /// AddQuartzHostedService aufrufen (siehe <see cref="MonitoringWriter"/>) und in AddQuartz
    /// <see cref="RecordingJobFactory"/> eintragen.
    /// </summary>
    public static IServiceCollection AddJobMonitoring(this IServiceCollection services)
    {
        services.AddSingleton<JobMonitor>();
        services.AddSingleton<ILoggerProvider, JobLogProvider>();
        services.AddKickbaseAssistantMonitoring(ServiceHeartbeat.Worker);
        services.AddHostedService<JobRegistration>();

        return services;
    }

    /// <summary>
    /// Plant nach dem Start des Workers ausgefallene Läufe ein und meldet alle Jobs mit ihrem Zeitplan an.
    /// </summary>
    private sealed class JobRegistration(
        ISchedulerFactory schedulerFactory,
        JobMonitor monitor,
        IHostApplicationLifetime lifetime,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<JobRegistration> logger)
        : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Vorher kennt Quartz seine Jobs noch nicht.
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var registration = lifetime.ApplicationStarted.Register(started.SetResult);
            try
            {
                await started.Task.WaitAsync(stoppingToken);
                var scheduler = await schedulerFactory.GetScheduler(stoppingToken);
                await CatchUpAsync(scheduler, stoppingToken);
                monitor.Register(await JobSchedule.ReadAsync(scheduler, stoppingToken));
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Eine unbehandelte Ausnahme hier würde den ganzen Worker beenden.
                logger.LogError(ex, "Zeitplan der Jobs konnte nicht gelesen werden - der Admin-Bereich zeigt keine Läufe.");
            }
            catch (OperationCanceledException)
            {
                // Worker wird schon wieder beendet.
            }
        }

        private async Task CatchUpAsync(IScheduler scheduler, CancellationToken ct)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var runs = await MissedRuns.ScheduleAsync(
                    scheduler, scope.ServiceProvider.GetRequiredService<AppDbContext>(), timeProvider.GetUtcNow(), ct);
                foreach (var run in runs)
                {
                    logger.LogInformation(
                        "{JobName}: Lauf von {MissedAt:dd.MM. HH:mm} UTC ist ausgefallen und wird um {StartAt:HH:mm} UTC nachgeholt.",
                        run.JobName, run.MissedAt, run.StartAt);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Ausgefallene Läufe konnten nicht geprüft werden - weiter nach Zeitplan.");
            }
        }
    }
}
