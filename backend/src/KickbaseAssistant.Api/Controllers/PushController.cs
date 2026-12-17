using KickbaseAssistant.Api.Auth;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Api.Controllers;

/// <param name="Channel">Fehlt er, ist es Web-Push (so schickt es die Web-App).</param>
/// <param name="Endpoint">Web-Push: Adresse des Push-Dienstes. FCM: Registrierungs-Token der Android-App.</param>
/// <param name="P256dh">Nur Web-Push.</param>
/// <param name="Auth">Nur Web-Push.</param>
/// <param name="Alerts">Die Alarm-Arten, die an sein sollen; alle anderen werden abgeschaltet.</param>
public record PushSubscriptionRequest(
    [Required, MaxLength(1000)] string Endpoint,
    [MaxLength(200)] string? P256dh,
    [MaxLength(100)] string? Auth,
    PushChannel? Channel,
    NewsPushScope? NewsScope,
    IReadOnlyList<AlertKind>? Alerts,
    QuietHoursSettings? QuietHours);

/// <param name="From">Beginn, volle Stunde deutscher Zeit.</param>
/// <param name="To">Ende, volle Stunde deutscher Zeit (exklusiv); darf vor From liegen, dann geht es über Mitternacht.</param>
public record QuietHoursSettings(bool Enabled, [Range(0, 23)] int From, [Range(0, 23)] int To);

public record PushSettingsResponse(NewsPushScope NewsScope, IReadOnlyList<AlertKind> Alerts, QuietHoursSettings QuietHours);

public record PushEndpointRequest([Required, MaxLength(1000)] string Endpoint);

[ApiController]
[Route("api/push")]
public partial class PushController(
    AppDbContext dbContext, PushDispatcher pushDispatcher, IOptions<WebPushOptions> options) : ControllerBase
{
    [HttpGet("public-key")]
    public ActionResult GetPublicKey() => Ok(new { publicKey = options.Value.IsConfigured ? options.Value.PublicKey : null });

    /// <summary>
    /// Legt das Abo an oder frischt es auf. Nicht mitgeschickte Einstellungen bleiben unverändert,
    /// dadurch kann die App das bei jedem Start aufrufen und bekommt den aktuellen Stand zurück.
    /// </summary>
    [HttpPut("subscription")]
    public async Task<ActionResult<PushSettingsResponse>> Save([FromBody] PushSubscriptionRequest request, CancellationToken ct)
    {
        var channel = request.Channel ?? PushChannel.WebPush;
        if (channel == PushChannel.WebPush
            && (!options.Value.IsAllowedEndpoint(request.Endpoint)
                || string.IsNullOrEmpty(request.P256dh)
                || string.IsNullOrEmpty(request.Auth)))
        {
            return BadRequest("Unbekannter Push-Dienst oder unvollständiges Abo.");
        }

        if (channel == PushChannel.Fcm && !FcmTokenPattern().IsMatch(request.Endpoint))
        {
            return BadRequest("Ungültiger FCM-Token.");
        }

        var now = DateTimeOffset.UtcNow;
        var userId = User.UserId();
        var device = await dbContext.PushDevices.FirstOrDefaultAsync(entity => entity.Endpoint == request.Endpoint, ct);
        if (device is null)
        {
            device = new PushDevice
            {
                UserId = userId,
                Endpoint = request.Endpoint,
                P256dh = string.Empty,
                Auth = string.Empty,
                CreatedAt = now,
            };
            dbContext.PushDevices.Add(device);
        }
        else
        {
            // Gleiches Gerät, anderer Benutzer angemeldet: die Pushes gehören ab jetzt ihm.
            device.UserId = userId;
        }

        device.Channel = channel;
        device.P256dh = channel == PushChannel.WebPush ? request.P256dh! : string.Empty;
        device.Auth = channel == PushChannel.WebPush ? request.Auth! : string.Empty;
        device.NewsScope = request.NewsScope ?? device.NewsScope;
        if (request.Alerts is not null)
        {
            device.SetEnabledAlerts(request.Alerts);
        }

        if (request.QuietHours is { } quietHours)
        {
            device.QuietHoursEnabled = quietHours.Enabled;
            device.QuietFromHour = quietHours.From;
            device.QuietToHour = quietHours.To;
        }

        device.LastSeenAt = now;
        await dbContext.SaveChangesAsync(ct);

        return Ok(new PushSettingsResponse(
            device.NewsScope,
            device.GetEnabledAlerts(),
            new QuietHoursSettings(device.QuietHoursEnabled, device.QuietFromHour, device.QuietToHour)));
    }

    [HttpPost("unsubscribe")]
    public async Task<ActionResult> Delete([FromBody] PushEndpointRequest request, CancellationToken ct)
    {
        var userId = User.UserId();
        await dbContext.PushDevices.Where(device => device.Endpoint == request.Endpoint && device.UserId == userId).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpPost("test")]
    public async Task<ActionResult> SendTest([FromBody] PushEndpointRequest request, CancellationToken ct)
    {
        var userId = User.UserId();
        var devices = await dbContext.PushDevices.AsNoTracking()
            .Where(device => device.Endpoint == request.Endpoint && device.UserId == userId)
            .ToListAsync(ct);
        var notification = new AppNotification("✅ Push funktioniert", "So kommen ab jetzt News und Alarme an.", Url: "news");
        var delivered = await pushDispatcher.SendAsync(devices, notification, ct, respectQuietHours: false);

        return Ok(new { delivered = delivered > 0 });
    }

    // FCM-Tokens bestehen aus Buchstaben, Ziffern, '-', '_' und ':'.
    [GeneratedRegex("^[A-Za-z0-9_:-]{20,1000}$")]
    private static partial Regex FcmTokenPattern();
}
