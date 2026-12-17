using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Notifications;

/// <summary>
/// Einziger Einstieg für alle Kickbase-Alarme: geht an die Geräte des betroffenen Benutzers und, für
/// Admins, zusätzlich an ntfy, solange dort ein Topic konfiguriert ist (ntfy gehört dem Server-Betreiber).
/// </summary>
public class AlertPushService(
    NtfyPushService ntfyPushService, PushDispatcher pushDispatcher, AppDbContext dbContext, ILogger<AlertPushService> logger)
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
        ["moneybag"] = "💰",
        ["rotating_light"] = "🚨",
        ["see_no_evil"] = "🙈",
        ["soccer"] = "⚽",
        ["tada"] = "🎉",
        ["trophy"] = "🏆",
        ["warning"] = "⚠️",
        ["yellow_square"] = "🟨",
    };

    /// <param name="userId">Benutzer, dem der Alarm gilt; nur seine Geräte bekommen ihn.</param>
    /// <param name="kind">Art des Alarms; Geräte, die diese Art abgeschaltet haben, bekommen ihn nicht.</param>
    /// <param name="route">Seite der App, die ein Tippen auf die Benachrichtigung öffnet, z. B. "kader".</param>
    public async Task SendAsync(
        string userId, AlertKind kind, string title, string message, string tags, string route, CancellationToken ct = default)
    {
        if (!ntfyPushService.IsConfigured && !pushDispatcher.IsConfigured)
        {
            logger.LogWarning("Weder App-Push noch ntfy ist konfiguriert - Push wird übersprungen: {Title}", title);
            return;
        }

        if (pushDispatcher.IsConfigured)
        {
            // Die Bitmaske lässt sich nicht sinnvoll in SQL filtern; es sind ohnehin nur wenige Geräte.
            var devices = (await dbContext.PushDevices.AsNoTracking().Where(device => device.UserId == userId).ToListAsync(ct))
                .Where(device => device.IsAlertEnabled(kind))
                .ToList();
            await pushDispatcher.SendAsync(devices, new AppNotification(WithEmoji(title, tags), message, route), ct);
        }

        if (ntfyPushService.IsConfigured && await dbContext.Users.AnyAsync(user => user.Id == userId && user.IsAdmin, ct))
        {
            await ntfyPushService.SendAsync(title, message, tags, ct);
        }
    }

    /// <summary>Hinweis an alle Admins, unabhängig von ihren Alarm-Einstellungen.</summary>
    public async Task SendToAdminsAsync(string title, string message, string route, CancellationToken ct = default)
    {
        if (!pushDispatcher.IsConfigured)
        {
            return;
        }

        var devices = await dbContext.PushDevices.AsNoTracking()
            .Where(device => dbContext.Users.Any(user => user.Id == device.UserId && user.IsAdmin))
            .ToListAsync(ct);
        await pushDispatcher.SendAsync(devices, new AppNotification($"👤 {title}", message, route), ct);
    }

    private static string WithEmoji(string title, string tags)
    {
        var emoji = tags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(tag => EmojiByTag.GetValueOrDefault(tag))
            .FirstOrDefault(symbol => symbol is not null);
        return emoji is null ? title : $"{emoji} {title}";
    }
}
