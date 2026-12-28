using KickbaseAssistant.Domain.News;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Notifications;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Holt die neuesten LigaInsider-News und schickt unbekannte als Web-Push an die App. Gespeichert
/// wird vor dem Versand: schlägt ein Push fehl, geht höchstens eine Meldung verloren, statt dass sie
/// bei jedem Lauf erneut kommt. Der allererste Lauf füllt nur die Datenbank.
///
/// Vereins-News (etwa die offizielle Startelf) kommen nicht in die News-Liste und nicht als Push.
/// Neue davon gehen nach den News an den OfficialLineupService (Startelf-Wahrscheinlichkeit und
/// Aufstellungs-Wächter); welche schon dran waren, merkt sich <see cref="SeenClubNews"/>. Ein Fehler
/// dort hält die News nicht auf - sie sind dann schon verschickt.
/// </summary>
[JobInfo("News von LigaInsider", "Sucht neue Meldungen und offizielle Aufstellungen und verschickt sie als Push.")]
[DisallowConcurrentExecution]
public class LigaInsiderNewsJob(
    LigaInsiderClient ligaInsiderClient,
    NewsPushService newsPushService,
    OfficialLineupService officialLineupService,
    SeenClubNews seenClubNews,
    AppDbContext dbContext,
    ILogger<LigaInsiderNewsJob> logger) : IJob
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(90);

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;

        IReadOnlyList<LigaInsiderNews> latest;
        try
        {
            latest = await ligaInsiderClient.GetLatestNewsAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "LigaInsider: News konnten nicht geladen werden.");
            return;
        }

        await StoreAndPushAsync([.. latest.Where(news => !news.IsClubNews)], ct);
        await ApplyOfficialLineupsAsync(seenClubNews.TakeUnseen(latest.Where(news => news.IsClubNews)), ct);
    }

    private async Task StoreAndPushAsync(IReadOnlyList<LigaInsiderNews> latest, CancellationToken ct)
    {
        var latestIds = latest.Select(news => news.Id).ToList();
        var knownIds = await dbContext.LigaInsiderNews
            .Where(item => latestIds.Contains(item.Id))
            .Select(item => item.Id)
            .ToListAsync(ct);
        var unknown = latest.Where(news => !knownIds.Contains(news.Id)).OrderBy(news => news.Id).ToList();
        if (unknown.Count == 0)
        {
            return;
        }

        var isFirstRun = !await dbContext.LigaInsiderNews.AnyAsync(ct);
        var players = await dbContext.Players
            .Select(player => new KickbasePlayerReference(player.Id, player.Name, player.TeamName, player.FirstName))
            .ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        var newItems = unknown
            .Select(news => new LigaInsiderNewsItem
            {
                Id = news.Id,
                Title = news.Title,
                Url = news.Url,
                PlayerName = news.PlayerName,
                TeamName = news.TeamName,
                Category = news.Category,
                PlayerId = LigaInsiderPlayerResolver.Resolve(news, players),
                FirstSeenAt = now,
            })
            .ToList();

        dbContext.LigaInsiderNews.AddRange(newItems);
        await dbContext.SaveChangesAsync(ct);

        var retentionLimit = now - Retention;
        await dbContext.LigaInsiderNews.Where(item => item.FirstSeenAt < retentionLimit).ExecuteDeleteAsync(ct);

        if (!isFirstRun)
        {
            await newsPushService.SendAsync(newItems, ct);
        }

        logger.LogInformation(
            "LigaInsider-News: {NewCount} neu, davon {MatchedCount} einem Kickbase-Spieler zugeordnet.",
            newItems.Count, newItems.Count(item => item.PlayerId is not null));
    }

    /// <summary>Offizielle Aufstellungen unter den neuen Vereins-News übernehmen.</summary>
    private async Task ApplyOfficialLineupsAsync(IReadOnlyList<LigaInsiderNews> clubNews, CancellationToken ct)
    {
        if (clubNews.Count == 0)
        {
            return;
        }

        try
        {
            await officialLineupService.ApplyAsync(clubNews, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "LigaInsider: offizielle Aufstellung aus den News konnte nicht übernommen werden.");
        }
    }
}

/// <summary>
/// Vereins-News, die der LigaInsiderNewsJob schon an den OfficialLineupService gegeben hat. Nur im
/// Speicher: nach einem Neustart kommt jede einmal neu dran. Das ist harmlos - es zählen nur
/// Aufstellungen zu einem Ligaspiel um diese Zeit, und dieselbe Einstufung noch einmal löst keine
/// Meldung aus.
/// </summary>
public sealed class SeenClubNews
{
    private readonly HashSet<long> _ids = [];
    private readonly Lock _lock = new();

    /// <summary>Die noch nicht gesehenen News; ab jetzt gelten sie als gesehen.</summary>
    public IReadOnlyList<LigaInsiderNews> TakeUnseen(IEnumerable<LigaInsiderNews> news)
    {
        lock (_lock)
        {
            return [.. news.Where(item => _ids.Add(item.Id))];
        }
    }
}
