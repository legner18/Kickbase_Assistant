using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Einziger Einstieg für alle Kickbase-Alarme: geht per Web-Push an die App und zusätzlich an ntfy,
/// solange dort ein Topic konfiguriert ist.
/// </summary>
public class AlertPushService(
    NtfyPushService ntfyPushService, WebPushService webPushService, AppDbContext dbContext, ILogger<AlertPushService> logger)
{
    // ntfy macht aus diesen Tags selbst Emojis vor dem Titel, für Web-Push muss das hier passieren.
    private static readonly Dictionary<string, string> EmojiByTag = new()
    {
        ["arrow_up"] = "⬆️",
        ["bar_chart"] = "📊",
        ["chart_with_downwards_trend"] = "📉",
        ["handshake"] = "🤝",
        ["hourglass_flowing_sand"] = "⏳",
        ["money_with_wings"] = "💸",
        ["rotating_light"] = "🚨",
        ["see_no_evil"] = "🙈",
        ["soccer"] = "⚽",
        ["trophy"] = "🏆",
        ["warning"] = "⚠️",
        ["yellow_square"] = "🟨",
    };

    /// <param name="route">Seite der App, die ein Tippen auf die Benachrichtigung öffnet, z. B. "kader".</param>
    public async Task SendAsync(string title, string message, string tags, string route, CancellationToken ct = default)
    {
        if (!ntfyPushService.IsConfigured && !webPushService.IsConfigured)
        {
            logger.LogWarning("Weder Web-Push noch ntfy ist konfiguriert - Push wird übersprungen: {Title}", title);
            return;
        }

        if (webPushService.IsConfigured)
        {
            var devices = await dbContext.PushDevices.AsNoTracking().Where(device => device.AlertsEnabled).ToListAsync(ct);
            await webPushService.SendAsync(devices, new AppNotification(WithEmoji(title, tags), message, route), ct);
        }

        if (ntfyPushService.IsConfigured)
        {
            await ntfyPushService.SendAsync(title, message, tags, ct);
        }
    }

    private static string WithEmoji(string title, string tags)
    {
        var emoji = tags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(tag => EmojiByTag.GetValueOrDefault(tag))
            .FirstOrDefault(symbol => symbol is not null);
        return emoji is null ? title : $"{emoji} {title}";
    }
}
