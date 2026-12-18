using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure;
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

    /// <summary>Meldet alle Jobs mit ihrem Zeitplan an, sobald der Worker gestartet ist.</summary>
    private sealed class JobRegistration(
        ISchedulerFactory schedulerFactory, JobMonitor monitor, IHostApplicationLifetime lifetime, ILogger<JobRegistration> logger)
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
                monitor.Register(await JobSchedule.ReadAsync(await schedulerFactory.GetScheduler(stoppingToken), stoppingToken));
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
    }
}
