using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Bringt die Spieltagspunkte aller Spieler, die in der App vorkommen, einmal in der Nacht auf den
/// neuesten Stand. Was dazugehört, steht in <see cref="MatchdayPointsSyncService.SyncAllAsync"/>.
/// </summary>
[JobInfo("Spieltagspunkte der Spieler", "Lädt Punkte und Einsatzminuten aller Spieltage, auch nachträgliche Korrekturen.", MissedRun = MissedRun.NextDay)]
[DisallowConcurrentExecution]
public class PlayerMatchdayIngestJob(MatchdayPointsSyncService syncService) : IJob
{
    public Task Execute(IJobExecutionContext context) => syncService.SyncAllAsync(context.CancellationToken);
}
