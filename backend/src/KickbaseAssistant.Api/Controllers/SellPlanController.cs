using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

[ApiController]
[Route("api/leagues/{leagueId}/sell-plan")]
public class SellPlanController(AppDbContext dbContext, PlayerMetricsService playerMetricsService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Get(string leagueId, CancellationToken ct)
    {
        var league = await dbContext.Leagues.FindAsync([leagueId], ct);
        var userId = User.UserId();
        if (league is null)
        {
            return NotFound();
        }

        var squadPlayers = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.ManagerId == userId)
            .Select(m => m.Player!)
            .ToListAsync(ct);

        var lockedIds = (await dbContext.PlayerSaleLocks
            .Where(l => l.LeagueId == leagueId && l.UserId == userId)
            .Select(l => l.PlayerId)
            .ToListAsync(ct)).ToHashSet();

        // Nur Anzeige (siehe GetSquad-Kommentar) - nie Teil der Optimierer-Eingabe (SellCandidate),
        // damit Kaufpreis/Gewinn-Verlust gar nicht erst in die Zielfunktion gelangen kann.
        // Nur der Kauf, der zum heutigen Besitz gehört - nach Verkauf und Rückkauf nicht der alte.
        var purchasePrices = (await dbContext.LoadAcquisitionsAsync(leagueId, userId, squadPlayers.Select(p => p.Id).ToList(), ct))
            .Where(a => a.Value.Kind == AcquisitionKind.Bought)
            .ToDictionary(a => a.Key, a => (int)a.Value.Value!.Value);

        var startProbabilities = await dbContext.LoadStartProbabilitiesAsync(squadPlayers.ConvertAll(p => p.Id), ct);
        var candidates = new List<SellCandidate>();
        foreach (var player in squadPlayers)
        {
            var expectedPoints = await playerMetricsService.ComputeExpectedPointsAsync(player.Id, player.AveragePoints, ct);
            candidates.Add(new SellCandidate(
                player.Id, player.Name, player.Position, player.MarketValue, expectedPoints,
                startProbabilities.GetValueOrDefault(player.Id, StartingChanceCalculator.UnknownProbability), lockedIds.Contains(player.Id)));
        }

        var balanceStatus = await dbContext.LeagueBalanceStatuses.FirstOrDefaultAsync(s => s.LeagueId == leagueId && s.UserId == userId, ct);
        var balance = balanceStatus?.Balance ?? 0;

        var combinations = SellPlanOptimizer.FindBestCombinations(candidates, balance, targetBalance: 0);

        return Ok(new
        {
            balance,
            candidates = candidates.Select(c => new
            {
                playerId = c.PlayerId,
                playerName = c.PlayerName,
                position = c.Position,
                marketValue = c.MarketValue,
                expectedPoints = c.ExpectedPoints,
                startProbability = c.StartProbability,
                locked = c.Locked,
                purchasePrice = purchasePrices.TryGetValue(c.PlayerId, out var price) ? (int?)price : null,
                profitLoss = purchasePrices.TryGetValue(c.PlayerId, out var priceForDelta) ? (int?)(c.MarketValue - priceForDelta) : null,
            }),
            combinations = combinations.Select(combo => new
            {
                playerIds = combo.PlayerIds,
                playerNames = combo.PlayerIds.Select(id => candidates.First(c => c.PlayerId == id).PlayerName),
                proceeds = combo.Proceeds,
                lostExpectedPoints = combo.LostExpectedPoints,
                remainingSquadSize = combo.RemainingSquadSize,
                resultingBalance = combo.ResultingBalance,
                openSlots = combo.OpenSlots,
            }),
        });
    }

    [HttpPost("lock/{playerId}")]
    public async Task<ActionResult> ToggleLock(string leagueId, string playerId, CancellationToken ct)
    {
        var userId = User.UserId();
        var existing = await dbContext.PlayerSaleLocks
            .FirstOrDefaultAsync(l => l.LeagueId == leagueId && l.UserId == userId && l.PlayerId == playerId, ct);

        bool locked;
        if (existing is null)
        {
            dbContext.PlayerSaleLocks.Add(new PlayerSaleLock { UserId = userId, LeagueId = leagueId, PlayerId = playerId });
            locked = true;
        }
        else
        {
            dbContext.PlayerSaleLocks.Remove(existing);
            locked = false;
        }

        await dbContext.SaveChangesAsync(ct);
        return Ok(new { locked });
    }
}
