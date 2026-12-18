using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

[ApiController]
[Route("api/leagues/{leagueId}/market-scan")]
public class MarketScanController(AppDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> GetScan(string leagueId, CancellationToken ct)
    {
        // Abgelaufene Angebote bleiben bis zum nächsten Scan in der Tabelle, sind aber nicht mehr kaufbar.
        var now = DateTimeOffset.UtcNow;
        var startProbabilities = dbContext.CurrentStartProbabilities(now);
        var results = await dbContext.MarketScanResults
            .Where(r => r.LeagueId == leagueId && r.ExpiresAt > now)
            .Include(r => r.Player)
            .OrderByDescending(r => r.OverallScore)
            .Select(r => new
            {
                playerId = r.PlayerId,
                playerName = r.Player!.Name,
                teamId = r.Player.TeamId,
                teamName = r.Player.TeamName,
                position = r.Player.Position,
                price = r.Price,
                offerCount = r.OfferCount,
                expiresAt = r.ExpiresAt,
                momentumScore = r.MomentumScore,
                lineupScore = r.LineupScore,
                fixtureScore = r.FixtureScore,
                overallScore = r.OverallScore,
                marketValueChangeAbs = r.MarketValueChangeAbs,
                marketValueChangePercent = r.MarketValueChangePercent,
                dayChangeAbs = r.DayChangeAbs,
                dayChangePercent = r.DayChangePercent,
                // Letzte Tagesänderung aus den täglichen Marktwert-Schnappschüssen, wie "MW heute"
                // im Kader. Unabhängig davon, ob der Scan vor oder nach Kickbases Update lief.
                latestMarketValueChange = dbContext.MarketValueSnapshots
                    .Where(s => s.PlayerId == r.PlayerId)
                    .OrderByDescending(s => s.Date)
                    .Select(s => (int?)s.MarketValueChange)
                    .FirstOrDefault(),
                startProbability = startProbabilities
                    .Where(l => l.PlayerId == r.PlayerId)
                    .Select(l => (int?)l.StartProbability)
                    .FirstOrDefault(),
                // Ein Marktangebot ist ein Verkauf, aber der Spieler bleibt bis zum Zuschlag im
                // Kader des bisherigen Besitzers - genau das findet sich hier in SquadMemberships.
                ownerManagerName = dbContext.SquadMemberships
                    .Where(m => m.LeagueId == leagueId && m.PlayerId == r.PlayerId)
                    .Select(m => (string?)m.ManagerName)
                    .FirstOrDefault(),
                scannedAt = r.ScannedAt,
            })
            .ToListAsync(ct);

        return Ok(results);
    }
}
