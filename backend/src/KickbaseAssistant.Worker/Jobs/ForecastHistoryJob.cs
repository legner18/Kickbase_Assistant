using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>Hält die Prognosen vor dem Anpfiff fest, siehe <see cref="ForecastHistoryService"/>. Nur Datenbank.</summary>
[JobInfo("Prognosen festhalten", "Speichert die Punkte-Prognosen vor dem Anpfiff, um sie später mit den echten Punkten zu vergleichen.")]
[DisallowConcurrentExecution]
public class ForecastHistoryJob(ForecastHistoryService forecastHistoryService) : IJob
{
    public Task Execute(IJobExecutionContext context) => forecastHistoryService.SaveUpcomingAsync(context.CancellationToken);
}
