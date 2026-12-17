using KickbaseAssistant.Domain.News;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Holt die neuesten LigaInsider-News und schickt unbekannte als Web-Push an die App. Gespeichert
/// wird vor dem Versand: schlägt ein Push fehl, geht höchstens eine Meldung verloren, statt dass sie
/// bei jedem Lauf erneut kommt. Der allererste Lauf füllt nur die Datenbank.
/// </summary>
[DisallowConcurrentExecution]
public class LigaInsiderNewsJob(
    LigaInsiderClient ligaInsiderClient,
    NewsPushService newsPushService,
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
            .Select(player => new KickbasePlayerReference(player.Id, player.Name, player.TeamName))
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
}
