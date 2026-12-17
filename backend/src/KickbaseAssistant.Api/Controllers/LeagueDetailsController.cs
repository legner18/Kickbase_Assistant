using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Detailseiten der Android-App (Phase 3): alles zu einem Spieler bzw. Manager, was von der Liga
/// abhängt. Die ligaunabhängigen Spielerdaten (Status, Gegner, Quoten, Prognose) kommen weiter
/// aus GET api/players/{id}.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}")]
public class LeagueDetailsController(
    AppDbContext dbContext,
    MarketValueHistoryService marketValueHistory,
    KickbaseApiClient kickbaseApiClient,
    IMemoryCache cache,
    ILogger<LeagueDetailsController> logger) : ControllerBase
{
    private const int MaxNews = 10;
    private const int MaxTransfers = 100;

    [HttpGet("players/{playerId}/details")]
    public async Task<ActionResult> GetPlayerDetails(string leagueId, string playerId, CancellationToken ct)
    {
        var userId = User.UserId();
        var league = await dbContext.Leagues.FindAsync([leagueId], ct);
        var player = await dbContext.Players.FindAsync([playerId], ct);
        if (league is null || player is null)
        {
            return NotFound();
        }

        var owner = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.PlayerId == playerId)
            .Select(m => new { m.ManagerId, m.ManagerName })
            .FirstOrDefaultAsync(ct);

        // Letzter Kauf des heutigen Besitzers; fehlt, wenn er den Spieler vor Beginn der
        // Transfer-Aufzeichnung hatte.
        var purchase = owner is null
            ? null
            : await dbContext.LeagueTransfers
                .Where(t => t.LeagueId == leagueId && t.ManagerId == owner.ManagerId && t.PlayerId == playerId && t.Type == TransferType.Buy)
                .OrderByDescending(t => t.OccurredAt)
                .Select(t => new { price = t.Price, boughtAt = t.OccurredAt })
                .FirstOrDefaultAsync(ct);

        var listing = await dbContext.MarketScanResults
            .Where(r => r.LeagueId == leagueId && r.PlayerId == playerId)
            .Select(r => new { price = r.Price, expiresAt = r.ExpiresAt, offerCount = r.OfferCount })
            .FirstOrDefaultAsync(ct);

        var transfers = await dbContext.LeagueTransfers
            .Where(t => t.LeagueId == leagueId && t.PlayerId == playerId)
            .OrderByDescending(t => t.OccurredAt)
            .Take(MaxTransfers)
            .Select(t => new
            {
                managerId = t.ManagerId,
                managerName = t.ManagerName,
                type = t.Type,
                price = t.Price,
                otherManagerName = t.OtherManagerName,
                occurredAt = t.OccurredAt,
            })
            .ToListAsync(ct);

        var news = await dbContext.LigaInsiderNews
            .Where(n => n.PlayerId == playerId)
            .OrderByDescending(n => n.FirstSeenAt)
            .Take(MaxNews)
            .Select(n => new { id = n.Id, title = n.Title, url = n.Url, category = n.Category, firstSeenAt = n.FirstSeenAt })
            .ToListAsync(ct);

        IReadOnlyList<MarketValuePoint> history;
        IReadOnlyList<MatchdayPoints> performance;
        using (KickbaseAccountContext.Use(userId))
        {
            history = await marketValueHistory.GetAsync(league.CompetitionId, playerId, ct);
            performance = await LoadPerformanceAsync(league.CompetitionId, playerId, ct);
        }

        return Ok(new
        {
            owner = owner is null ? null : new { managerId = owner.ManagerId, managerName = owner.ManagerName, isMe = owner.ManagerId == userId },
            purchase = purchase is null
                ? null
                : new { purchase.price, purchase.boughtAt, profit = player.MarketValue - purchase.price },
            listing,
            marketValueHistory = history.Select(p => new { date = p.Date, marketValue = p.MarketValue }),
            performance,
            transfers,
            news,
        });
    }

    [HttpGet("managers/{managerId}/details")]
    public async Task<ActionResult> GetManagerDetails(string leagueId, string managerId, CancellationToken ct)
    {
        var userId = User.UserId();
        var league = await dbContext.Leagues.FindAsync([leagueId], ct);
        if (league is null)
        {
            return NotFound();
        }

        var squad = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.ManagerId == managerId)
            .Select(m => new { m.PlayerId, m.ManagerName, m.Player!.MarketValue })
            .ToListAsync(ct);
        var stat = await dbContext.LeagueManagerStats
            .FirstOrDefaultAsync(s => s.LeagueId == leagueId && s.ManagerId == managerId, ct);
        var managerName = stat?.ManagerName ?? squad.FirstOrDefault()?.ManagerName;
        if (managerName is null)
        {
            return NotFound();
        }

        var isMe = managerId == userId;
        var since = DateTimeOffset.UtcNow.AddDays(-MarketValueHistoryService.Days);

        var allTransfers = await dbContext.LeagueTransfers
            .Where(t => t.LeagueId == leagueId && t.ManagerId == managerId)
            .OrderByDescending(t => t.OccurredAt)
            .Select(t => new
            {
                playerId = t.PlayerId,
                playerName = t.PlayerName,
                type = t.Type,
                price = t.Price,
                otherManagerName = t.OtherManagerName,
                overpayPercent = t.OverpayPercent,
                occurredAt = t.OccurredAt,
            })
            .ToListAsync(ct);

        var matchdays = await dbContext.ManagerMatchdayResults
            .Where(r => r.LeagueId == leagueId && r.ManagerId == managerId)
            .OrderBy(r => r.MatchdayNumber)
            .Select(r => new { matchdayNumber = r.MatchdayNumber, points = r.Points, rank = r.MatchdayRank })
            .ToListAsync(ct);

        // Eigener Kontostand ist exakt (Kickbase liefert ihn nur dem Konto selbst), bei allen
        // anderen ist es die Schätzung aus der Liga-Analyse.
        var ownBalance = isMe
            ? await dbContext.LeagueBalanceStatuses.FirstOrDefaultAsync(b => b.LeagueId == leagueId && b.UserId == userId, ct)
            : null;
        object? balance = ownBalance is not null
            ? new { amount = ownBalance.Balance, isExact = true, updatedAt = ownBalance.UpdatedAt }
            : stat is not null
                ? new { amount = stat.EstimatedBudget, isExact = false, updatedAt = stat.UpdatedAt }
                : null;

        var recent = allTransfers.Where(t => t.occurredAt >= since).ToList();
        var relevantPlayers = squad.Select(s => s.PlayerId).Concat(recent.Select(t => t.playerId)).Distinct().ToList();
        IReadOnlyDictionary<string, IReadOnlyList<MarketValuePoint>> histories;
        using (KickbaseAccountContext.Use(userId))
        {
            histories = await marketValueHistory.GetManyAsync(league.CompetitionId, relevantPlayers, ct);
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var teamValueHistory = TeamValueHistoryCalculator.Calculate(
            squad.Select(s => s.PlayerId),
            recent.Select(t => new SquadChange(t.playerId, t.type, DateOnly.FromDateTime(t.occurredAt.UtcDateTime))),
            histories,
            today.AddDays(-MarketValueHistoryService.Days + 1),
            today);

        return Ok(new
        {
            managerId,
            managerName,
            isMe,
            seasonPoints = stat?.SeasonPoints,
            seasonRank = stat?.SeasonRank,
            teamValue = squad.Sum(s => (long)s.MarketValue),
            squadSize = squad.Count,
            balance,
            transferCount = allTransfers.Count,
            transferBalance = allTransfers.Sum(t => t.type == TransferType.Sell ? (long)t.price : -t.price),
            averageOverpayPercent = stat?.AverageOverpayPercent,
            teamValueHistory = teamValueHistory.Select(p => new
            {
                date = p.Date,
                teamValue = p.TeamValue,
                playerCount = p.PlayerCount,
                missingPlayers = p.MissingPlayers,
            }),
            matchdays,
            transfers = allTransfers.Take(MaxTransfers),
        });
    }

    public record MatchdayPoints(int MatchdayNumber, int Points, int MinutesPlayed, bool StartedInLineup);

    /// <summary>
    /// Punkte je Spieltag der laufenden Saison. Gespeichert sind sie für alle Spieler aus den
    /// Kadern der Ligen; für Spieler nur auf dem Transfermarkt fragt der Server Kickbase direkt.
    /// </summary>
    private async Task<IReadOnlyList<MatchdayPoints>> LoadPerformanceAsync(string competitionId, string playerId, CancellationToken ct)
    {
        var stored = await dbContext.PlayerMatchdayPerformances
            .Where(p => p.PlayerId == playerId)
            .Select(p => new { p.SeasonId, p.MatchdayNumber, p.Points, p.MinutesPlayed, p.StartedInLineup })
            .ToListAsync(ct);
        if (stored.Count > 0)
        {
            var season = stored.MaxBy(p => int.TryParse(p.SeasonId, out var id) ? id : 0)!.SeasonId;
            return stored
                .Where(p => p.SeasonId == season)
                .OrderBy(p => p.MatchdayNumber)
                .Select(p => new MatchdayPoints(p.MatchdayNumber, p.Points, p.MinutesPlayed, p.StartedInLineup))
                .ToList();
        }

        var key = $"player-performance:{competitionId}:{playerId}";
        if (cache.TryGetValue(key, out IReadOnlyList<MatchdayPoints>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var seasons = await kickbaseApiClient.GetPlayerPerformanceAsync(competitionId, playerId, ct);
            var current = seasons.MaxBy(s => int.TryParse(s.SeasonId, out var id) ? id : 0);
            IReadOnlyList<MatchdayPoints> result = current is null
                ? []
                : current.Matchdays
                    .OrderBy(m => m.Day)
                    .Select(m =>
                    {
                        var minutes = m.MinutesPlayedRaw is not null && int.TryParse(m.MinutesPlayedRaw.TrimEnd('\''), out var parsed) ? parsed : 0;
                        return new MatchdayPoints(m.Day, m.Points ?? 0, minutes, minutes >= 60);
                    })
                    .ToList();
            cache.Set(key, result, TimeSpan.FromHours(1));
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Spieltagspunkte für Spieler {PlayerId} konnten nicht bei Kickbase geladen werden.", playerId);
            return [];
        }
    }
}
