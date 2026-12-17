using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

[ApiController]
[Route("api/news")]
public class NewsController(AppDbContext dbContext) : ControllerBase
{
    private const int MaxItems = 100;

    /// <summary>Nur Überschrift und Link zum Original, die Artikel selbst bleiben bei LigaInsider.</summary>
    [HttpGet]
    public async Task<ActionResult> GetLatest([FromQuery] bool onlySquad, CancellationToken ct)
    {
        var ownPlayerIds = dbContext.OwnSquadPlayerIds(User.UserId());
        var news = await dbContext.LigaInsiderNews
            .Where(item => !onlySquad || (item.PlayerId != null && ownPlayerIds.Contains(item.PlayerId)))
            .OrderByDescending(item => item.FirstSeenAt)
            .ThenByDescending(item => item.Id)
            .Take(MaxItems)
            .Select(item => new
            {
                id = item.Id,
                title = item.Title,
                url = item.Url,
                playerId = item.PlayerId,
                playerName = item.PlayerName,
                teamName = item.TeamName,
                category = item.Category,
                firstSeenAt = item.FirstSeenAt,
                isOwnPlayer = item.PlayerId != null && ownPlayerIds.Contains(item.PlayerId),
            })
            .ToListAsync(ct);

        return Ok(news);
    }
}
