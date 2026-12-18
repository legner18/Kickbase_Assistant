using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Realtime;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Worker.Monitoring;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Hält den eigenen Kader und den Kontostand tagsüber aktuell, damit Verkaufsplaner, Kader und
/// Dashboard nach einem Kauf/Verkauf nicht bis zum abendlichen MarketValueSnapshotJob (22:01-22:45)
/// veraltete Spieler und einen veralteten Kontostand zeigen. Läuft alle 2 Minuten; was dabei je
/// Benutzer und Liga geladen und geschrieben wird, steht bei AppUserSquadSyncService. Nach einem
/// Transfer aus dem Activity-Feed lädt TransferFollowUpService die Beteiligten schon vorher nach -
/// LeagueDataLock.OwnSquadLock sorgt dafür, dass nie zwei gleichzeitig dieselben Zeilen schreiben.
///
/// Pausiert nachts (1-7 Uhr, wie LiveMarketJob) und rund um das Snapshot-Fenster (22:00-22:49),
/// weil MarketValueSnapshotJob dort minütlich dieselben SquadMembership-Zeilen schreibt.
///
/// Pusht "SquadUpdated" per SignalR nur, wenn sich Kader oder Kontostand tatsächlich geändert
/// haben - der Verkaufsplaner lädt daraufhin selbst neu.
/// </summary>
[JobInfo("Eigener Kader und Kontostand", "Hält Kader und Kontostand der Benutzer aktuell; Pause nachts und beim Marktwert-Update.")]
[DisallowConcurrentExecution]
public class OwnSquadSyncJob(
    AppUserSquadSyncService squadSync,
    LeagueDataLock dataLock,
    LiveHubClient liveHubClient,
    AppDbContext dbContext,
    ILogger<OwnSquadSyncJob> logger) : IJob
{
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        if (IsPaused(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, GermanyTimeZone)))
        {
            return;
        }

        IReadOnlySet<string> changedLeagueIds;
        await dataLock.OwnSquadLock.WaitAsync(ct);
        try
        {
            changedLeagueIds = await SyncAsync(ct);
        }
        finally
        {
            dataLock.OwnSquadLock.Release();
        }

        foreach (var leagueId in changedLeagueIds)
        {
            await liveHubClient.PublishSquadUpdateAsync(leagueId, ct);
        }

        if (changedLeagueIds.Count > 0)
        {
            logger.LogInformation("Kader-Sync: Änderungen in {Count} Liga(en) übernommen.", changedLeagueIds.Count);
        }
    }

    /// <returns>Ligen, in denen sich ein Kader oder Kontostand geändert hat.</returns>
    private async Task<IReadOnlySet<string>> SyncAsync(CancellationToken ct)
    {
        var changedLeagueIds = new HashSet<string>();
        foreach (var member in await dbContext.SyncMembersAsync(ct))
        {
            try
            {
                if (await squadSync.SyncAsync(member, ct))
                {
                    changedLeagueIds.Add(member.League.Id);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Kader-Sync: Liga {LeagueName} von {UserName} konnte nicht synchronisiert werden.", member.League.Name, member.UserName);
            }
        }

        await dbContext.SaveChangesAsync(ct);
        return changedLeagueIds;
    }

    private static bool IsPaused(DateTimeOffset germanyLocalTime) =>
        germanyLocalTime.Hour is >= 1 and < 7
        || (germanyLocalTime.Hour == 22 && germanyLocalTime.Minute < 50);
}
