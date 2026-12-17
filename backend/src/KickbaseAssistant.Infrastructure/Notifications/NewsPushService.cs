using KickbaseAssistant.Domain.News;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Notifications;

public class NewsPushService(WebPushService webPushService, AppDbContext dbContext)
{
    // Mehr neue News auf einmal gibt es praktisch nur nach einem Ausfall des Workers: dann kommt der
    // Rest als eine Sammelmeldung statt als Benachrichtigungs-Lawine.
    private const int MaxSinglePushes = 6;

    public async Task SendAsync(IReadOnlyList<LigaInsiderNewsItem> newItems, CancellationToken ct = default)
    {
        if (!webPushService.IsConfigured)
        {
            return;
        }

        var devices = await dbContext.PushDevices.AsNoTracking()
            .Where(device => device.NewsScope != NewsPushScope.Off)
            .ToListAsync(ct);
        if (devices.Count == 0)
        {
            return;
        }

        var ownPlayerIds = (await dbContext.OwnSquadPlayerIds().ToListAsync(ct)).ToHashSet();
        var ownNews = newItems.Where(IsOwnPlayer).ToList();
        var otherNews = newItems.Where(item => !IsOwnPlayer(item)).ToList();

        foreach (var item in ownNews)
        {
            await webPushService.SendAsync(devices, CreateNotification(item, isOwnPlayer: true), ct);
        }

        var allNewsDevices = devices.Where(device => device.NewsScope == NewsPushScope.All).ToList();
        if (otherNews.Count > MaxSinglePushes)
        {
            var summary = new AppNotification(
                $"📰 {otherNews.Count} neue LigaInsider-News",
                string.Join('\n', otherNews.Select(item => item.Title)),
                Url: "news",
                Tag: "news-summary",
                IsUrgent: false);
            await webPushService.SendAsync(allNewsDevices, summary, ct);
            return;
        }

        foreach (var item in otherNews)
        {
            await webPushService.SendAsync(allNewsDevices, CreateNotification(item, isOwnPlayer: false), ct);
        }

        bool IsOwnPlayer(LigaInsiderNewsItem item) => item.PlayerId is not null && ownPlayerIds.Contains(item.PlayerId);
    }

    private static AppNotification CreateNotification(LigaInsiderNewsItem item, bool isOwnPlayer)
    {
        var subject = item.PlayerName is null
            ? "LigaInsider"
            : item.TeamName is null ? item.PlayerName : $"{item.PlayerName} ({item.TeamName})";
        var ownMarker = isOwnPlayer ? "⭐ " : string.Empty;

        return new AppNotification(
            $"{ownMarker}{CategoryEmoji(item.Category)} {subject}",
            item.Title,
            item.Url,
            Tag: $"news-{item.Id}",
            IsUrgent: isOwnPlayer);
    }

    private static string CategoryEmoji(string? category) => category?.ToLowerInvariant() switch
    {
        "fit" => "✅",
        "angeschlagen" or "fraglich" => "🤕",
        "verletzt" or "verletzung" => "🚑",
        "aufbautraining" => "🏃",
        "gesperrt" => "🟥",
        _ => "📰",
    };
}
