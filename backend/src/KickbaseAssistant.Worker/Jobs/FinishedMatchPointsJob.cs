using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Trägt die Punkte gerade beendeter Spiele nach, statt damit bis zum nächtlichen
/// <see cref="PlayerMatchdayIngestJob"/> zu warten. Ohne beendetes Spiel fragt der Lauf Kickbase nicht.
/// Ein eigener Job, damit im Admin-Bereich ein gescheiterter Lauf in der Nacht sichtbar bleibt.
/// </summary>
[JobInfo("Spieltagspunkte nach Abpfiff", "Trägt die Punkte gerade beendeter Spiele bei den Spielern nach.")]
[DisallowConcurrentExecution]
public class FinishedMatchPointsJob(MatchdayPointsSyncService syncService) : IJob
{
    public Task Execute(IJobExecutionContext context) => syncService.SyncFinishedMatchesAsync(context.CancellationToken);
}
