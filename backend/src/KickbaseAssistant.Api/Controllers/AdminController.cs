using KickbaseAssistant.Api.Auth;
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
    ILogger<AdminController> logger) : ControllerBase
{
    public record AdminUserInfo(
        string Id, string Name, string Email, AppUserStatus Status, bool IsAdmin,
        DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, bool PasswordRejected, int LeagueCount);

    [HttpGet]
    public async Task<IReadOnlyList<AdminUserInfo>> List(CancellationToken ct)
    {
        var users = await dbContext.Users.AsNoTracking()
            .Select(u => new AdminUserInfo(
                u.Id, u.Name, u.Email, u.Status, u.IsAdmin, u.CreatedAt, u.LastLoginAt,
                u.CredentialsRejectedAt != null,
                dbContext.LeagueMembers.Count(m => m.UserId == u.Id && m.IsActive)))
            .ToListAsync(ct);
        return users
            .OrderBy(u => u.Status == AppUserStatus.Pending ? 0 : 1)
            .ThenBy(u => u.Name)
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
