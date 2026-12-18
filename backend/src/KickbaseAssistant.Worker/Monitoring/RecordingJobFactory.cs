using KickbaseAssistant.Infrastructure.Monitoring;
using Microsoft.Extensions.Options;
using Quartz;
using Quartz.Simpl;
using Quartz.Spi;

namespace KickbaseAssistant.Worker.Monitoring;

/// <summary>
/// Packt jeden Job in eine Hülle, die den Lauf bei <see cref="JobMonitor"/> festhält. Ein Listener von
/// Quartz reicht dafür nicht: die Log-Meldungen lassen sich dem Lauf nur zuordnen, wenn der Job
/// innerhalb desselben asynchronen Ablaufs gestartet wird.
/// </summary>
public class RecordingJobFactory(IServiceProvider services, IOptions<QuartzOptions> options, JobMonitor monitor)
    : MicrosoftDependencyInjectionJobFactory(services, options)
{
    public override IJob NewJob(TriggerFiredBundle bundle, IScheduler scheduler) =>
        new RecordedJob(base.NewJob(bundle, scheduler), monitor);

    private sealed class RecordedJob(IJob job, JobMonitor monitor) : IJob, IAsyncDisposable
    {
        public async Task Execute(IJobExecutionContext context)
        {
            var key = context.JobDetail.Key;
            var nextRunAt = await JobSchedule.NextRunAsync(context.Scheduler, key, context.CancellationToken);
            await monitor.RunAsync(key.Name, nextRunAt, () => job.Execute(context), context.CancellationToken);
        }

        /// <summary>Quartz gibt nach dem Lauf die Hülle zurück; der Scope des Jobs hängt an seinem Inhalt.</summary>
        public async ValueTask DisposeAsync()
        {
            if (job is IAsyncDisposable asyncDisposable)
            {
                await asyncDisposable.DisposeAsync();
            }
            else
            {
                (job as IDisposable)?.Dispose();
            }
        }
    }
}
