using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Stündlicher Liga-Sync je Konto, damit neue Ligen und verlassene (zu archivierende) Ligen zügig
/// erkannt werden, statt nur einmal täglich als Nebeneffekt von MarketValueSnapshotJob.
/// </summary>
[JobInfo("Ligen abgleichen", "Entdeckt neue Ligen der Benutzer und archiviert verlassene.")]
public class LeagueSyncJob(LeagueSyncService leagueSyncService, AppDbContext dbContext, ILogger<LeagueSyncJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var users = await dbContext.SyncUsers().Select(u => new { u.Id, u.Name }).ToListAsync(ct);
        foreach (var user in users)
        {
            try
            {
                var result = await leagueSyncService.SyncAsync(user.Id, ct);
                if (result.Created > 0 || result.Joined > 0 || result.Left > 0 || result.Archived > 0)
                {
                    logger.LogInformation(
                        "Liga-Sync {UserName}: {Created} neue Liga(en), {Joined} beigetreten, {Left} verlassen, {Archived} archiviert.",
                        user.Name, result.Created, result.Joined, result.Left, result.Archived);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Liga-Sync: Ligen von {UserName} konnten nicht geladen werden.", user.Name);
            }
        }
    }
}
