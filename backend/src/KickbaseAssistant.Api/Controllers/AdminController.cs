using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Auth;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>Konten freigeben und sperren. Nur für Admins.</summary>
[ApiController]
[Route("api/admin/users")]
[Authorize(Policy = SessionAuthDefaults.AdminPolicy)]
public class AdminController(
    AppDbContext dbContext,
    LeagueSyncService leagueSyncService,
    KickbaseTokenProvider tokenProvider,
    TimeProvider timeProvider,
    ILogger<AdminController> logger) : ControllerBase
{
    private static readonly int AlertKindCount = Enum.GetValues<AlertKind>().Length;

    public record SessionInfo(string DeviceName, AuthClient Client, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt);

    public record PushDeviceInfo(
        PushChannel Channel, NewsPushScope NewsScope, int AlertsEnabled, int AlertsTotal, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt);

    /// <remarks>Die Android-App nutzt dieselbe Liste: Felder nur ergänzen, nicht umbenennen.</remarks>
    public record AdminUserInfo(
        string Id, string Name, string Email, AppUserStatus Status, bool IsAdmin,
        DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, DateTimeOffset? LastActiveAt, bool PasswordRejected, int LeagueCount,
        KickbaseLoginState KickbaseLogin, DateTimeOffset? KickbaseCheckedAt, string? KickbaseError,
        IReadOnlyList<SessionInfo> Sessions, IReadOnlyList<PushDeviceInfo> PushDevices);

    [HttpGet]
    public async Task<IReadOnlyList<AdminUserInfo>> List(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var users = await dbContext.Users.AsNoTracking().ToListAsync(ct);
        var leagueCounts = await dbContext.LeagueMembers.Where(m => m.IsActive)
            .GroupBy(m => m.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.UserId, g => g.Count, ct);
        var sessions = (await dbContext.AuthSessions.AsNoTracking().Where(s => s.ExpiresAt > now)
                .OrderByDescending(s => s.LastUsedAt)
                .Select(s => new { s.UserId, Info = new SessionInfo(s.DeviceName, s.Client, s.CreatedAt, s.LastUsedAt) })
                .ToListAsync(ct))
            .ToLookup(s => s.UserId, s => s.Info);
        var pushDevices = (await dbContext.PushDevices.AsNoTracking().OrderByDescending(d => d.LastSeenAt).ToListAsync(ct))
            .ToLookup(d => d.UserId, d => new PushDeviceInfo(
                d.Channel, d.NewsScope, d.GetEnabledAlerts().Count, AlertKindCount, d.CreatedAt, d.LastSeenAt));

        return users
            .OrderBy(u => u.Status == AppUserStatus.Pending ? 0 : 1)
            .ThenBy(u => u.Name)
            .Select(u => new AdminUserInfo(
                u.Id, u.Name, u.Email, u.Status, u.IsAdmin, u.CreatedAt, u.LastLoginAt,
                sessions[u.Id].FirstOrDefault()?.LastUsedAt,
                u.CredentialsRejectedAt is not null,
                leagueCounts.GetValueOrDefault(u.Id),
                u.KickbaseLoginAt(now), u.KickbaseCheckedAt, u.KickbaseCheckError,
                sessions[u.Id].ToList(), pushDevices[u.Id].ToList()))
            .ToList();
    }

    /// <summary>Gibt ein wartendes oder gesperrtes Konto frei und lädt gleich seine Ligen.</summary>
    [HttpPost("{id}/approve")]
    public async Task<IActionResult> Approve(string id, CancellationToken ct)
    {
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return NotFound();
        }

        user.Status = AppUserStatus.Approved;
        await dbContext.SaveChangesAsync(ct);
        logger.LogInformation("{Admin} hat {UserName} freigegeben.", User.Identity?.Name, user.Name);

        try
        {
            await leagueSyncService.SyncAsync(user.Id, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ligen von {UserName} konnten nach der Freigabe nicht geladen werden - der Worker holt das nach.", user.Name);
        }

        return NoContent();
    }

    /// <summary>Sperrt ein Konto: es wird abgemeldet und nicht mehr geladen.</summary>
    [HttpPost("{id}/block")]
    public async Task<IActionResult> Block(string id, CancellationToken ct)
    {
        if (id == User.UserId())
        {
            return Problem("Du kannst dich nicht selbst sperren.", statusCode: StatusCodes.Status400BadRequest);
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return NotFound();
        }

        user.Status = AppUserStatus.Blocked;
        user.IsAdmin = false;
        await dbContext.SaveChangesAsync(ct);
        await dbContext.AuthSessions.Where(s => s.UserId == id).ExecuteDeleteAsync(ct);
        await dbContext.PushDevices.Where(d => d.UserId == id).ExecuteDeleteAsync(ct);
        tokenProvider.Forget(id);
        logger.LogInformation("{Admin} hat {UserName} gesperrt.", User.Identity?.Name, user.Name);
        return NoContent();
    }
}
