using System.ComponentModel.DataAnnotations;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Api.Controllers;

public record PushSubscriptionRequest(
    [Required, MaxLength(1000)] string Endpoint,
    [Required, MaxLength(200)] string P256dh,
    [Required, MaxLength(100)] string Auth,
    NewsPushScope? NewsScope,
    bool? AlertsEnabled);

public record PushEndpointRequest([Required, MaxLength(1000)] string Endpoint);

[ApiController]
[Route("api/push")]
public class PushController(
    AppDbContext dbContext, WebPushService webPushService, IOptions<WebPushOptions> options) : ControllerBase
{
    [HttpGet("public-key")]
    public ActionResult GetPublicKey() => Ok(new { publicKey = options.Value.IsConfigured ? options.Value.PublicKey : null });

    /// <summary>
    /// Legt das Abo an oder frischt es auf. Nicht mitgeschickte Einstellungen bleiben unverändert,
    /// dadurch kann die App das bei jedem Start aufrufen und bekommt den aktuellen Stand zurück.
    /// </summary>
    [HttpPut("subscription")]
    public async Task<ActionResult> Save([FromBody] PushSubscriptionRequest request, CancellationToken ct)
    {
        if (!options.Value.IsAllowedEndpoint(request.Endpoint))
        {
            return BadRequest("Unbekannter Push-Dienst.");
        }

        var now = DateTimeOffset.UtcNow;
        var device = await dbContext.PushDevices.FirstOrDefaultAsync(entity => entity.Endpoint == request.Endpoint, ct);
        if (device is null)
        {
            device = new PushDevice
            {
                Endpoint = request.Endpoint,
                P256dh = request.P256dh,
                Auth = request.Auth,
                CreatedAt = now,
            };
            dbContext.PushDevices.Add(device);
        }

        device.P256dh = request.P256dh;
        device.Auth = request.Auth;
        device.NewsScope = request.NewsScope ?? device.NewsScope;
        device.AlertsEnabled = request.AlertsEnabled ?? device.AlertsEnabled;
        device.LastSeenAt = now;
        await dbContext.SaveChangesAsync(ct);

        return Ok(new { newsScope = device.NewsScope, alertsEnabled = device.AlertsEnabled });
    }

    [HttpPost("unsubscribe")]
    public async Task<ActionResult> Delete([FromBody] PushEndpointRequest request, CancellationToken ct)
    {
        await dbContext.PushDevices.Where(device => device.Endpoint == request.Endpoint).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpPost("test")]
    public async Task<ActionResult> SendTest([FromBody] PushEndpointRequest request, CancellationToken ct)
    {
        var devices = await dbContext.PushDevices.AsNoTracking()
            .Where(device => device.Endpoint == request.Endpoint)
            .ToListAsync(ct);
        var notification = new AppNotification("✅ Push funktioniert", "So kommen ab jetzt News und Alarme an.", Url: "news");
        var delivered = await webPushService.SendAsync(devices, notification, ct);

        return Ok(new { delivered = delivered > 0 });
    }
}
