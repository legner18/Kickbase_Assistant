using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PlayerMatchdayPerformance = KickbaseAssistant.Domain.Players.PlayerMatchdayPerformance;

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

        // Einstand des heutigen Besitzers, egal ob ich oder ein anderer Manager: der Kauf, der zum
        // heutigen Besitz gehört, sonst sein Startwert. Fehlt, wenn nichts bekannt ist oder sein
        // letzter Transfer ein Verkauf ist (fremde Kader werden nur abends abgeglichen).
        var acquisition = owner is null
            ? (Acquisition?)null
            : (await dbContext.LoadAcquisitionsAsync(leagueId, owner.ManagerId, [playerId], ct)).GetValueOrDefault(playerId);
        var purchase = owner is not null && acquisition is { Value: { } acquisitionValue, AcquiredAt: { } acquiredAt } known
            ? new
            {
                price = acquisitionValue,
                boughtAt = acquiredAt,
                profit = player.MarketValue - acquisitionValue,
                managerId = owner.ManagerId,
                managerName = owner.ManagerName,
                isMe = owner.ManagerId == userId,
                isAssigned = known.Kind == AcquisitionKind.Assigned,
            }
            : null;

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
            purchase,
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
        // Wer die Liga verlassen hat, steht nur noch bei den Spieltagen - alte Links auf ihn gehen weiter.
        var managerName = stat?.ManagerName ?? squad.FirstOrDefault()?.ManagerName ?? await dbContext.ManagerMatchdayResults
            .Where(r => r.LeagueId == leagueId && r.ManagerId == managerId)
            .Select(r => r.ManagerName)
            .FirstOrDefaultAsync(ct);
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

        // Gewinn wie auf der Transfer-Bilanz-Seite der Web-App: je Verkauf Verkaufspreis minus Kauf
        // davor (bzw. Startwert). transferBalance (Verkäufe minus Käufe) bleibt für ältere Apps, ist
        // aber kein Gewinn - jeder gehaltene Kauf zählt dort voll als Minus.
        var (ledgerTransfers, assignedValues) = await dbContext.LoadLedgerInputAsync(leagueId, managerId, null, ct);
        var ledger = TransferLedger.Build(
            ledgerTransfers,
            squad.Select(s => new LedgerSquadPlayer(s.PlayerId, s.PlayerId, s.MarketValue)).ToList(),
            assignedValues);
        var closedBySale = ledger.Closed
            .GroupBy(c => (c.PlayerId, c.SoldAt))
            .ToDictionary(g => g.Key, g => g.First());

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
            realizedProfit = ledger.RealizedProfit,
            salesCount = ledger.Closed.Count,
            profitableSalesCount = ledger.ProfitableSalesCount,
            salesWithoutPurchaseCount = ledger.SalesWithoutAcquisitionValue.Count,
            unrealizedProfit = ledger.UnrealizedProfit,
            openPositionsCount = ledger.Open.Count,
            squadWithoutPurchaseCount = ledger.SquadPlayersWithoutAcquisitionValue.Count,
            averageOverpayPercent = stat?.AverageOverpayPercent,
            teamValueHistory = teamValueHistory.Select(p => new
            {
                date = p.Date,
                teamValue = p.TeamValue,
                playerCount = p.PlayerCount,
                missingPlayers = p.MissingPlayers,
            }),
            matchdays,
            transfers = allTransfers.Take(MaxTransfers).Select(t =>
            {
                ClosedPosition? closed = t.type == TransferType.Sell && closedBySale.TryGetValue((t.playerId, t.occurredAt), out var position)
                    ? position
                    : null;
                return new
                {
                    t.playerId,
                    t.playerName,
                    t.type,
                    t.price,
                    t.otherManagerName,
                    t.overpayPercent,
                    t.occurredAt,
                    // Nur bei Verkäufen mit bekanntem Kauf (oder Startwert) davor.
                    acquisitionValue = closed?.AcquisitionValue,
                    profit = closed?.Profit,
                };
            }),
        });
    }

    public record MatchdayPoints(int MatchdayNumber, int Points, int MinutesPlayed, bool StartedInLineup);

    /// <summary>
    /// Punkte je Spieltag der laufenden Saison, wie der Worker sie gespeichert hat
    /// (<see cref="MatchdayPointsSyncService"/>). Hat er den Spieler noch nicht oder fehlt ein Spiel, in dem
    /// er Punkte geholt hat, fragt der Server Kickbase direkt - sonst stünde dort "kein Einsatz".
    /// </summary>
    private async Task<IReadOnlyList<MatchdayPoints>> LoadPerformanceAsync(string competitionId, string playerId, CancellationToken ct)
    {
        var rows = await dbContext.PlayerMatchdayPerformances
            .Where(p => p.PlayerId == playerId)
            .Select(p => new { p.SeasonId, p.MatchdayNumber, p.Points, p.MinutesPlayed, p.StartedInLineup })
            .ToListAsync(ct);
        var season = PlayerMatchdayPerformance.CurrentSeasonId(rows.Select(p => p.SeasonId));
        var stored = rows
            .Where(p => p.SeasonId == season)
            .OrderBy(p => p.MatchdayNumber)
            .Select(p => new MatchdayPoints(p.MatchdayNumber, p.Points, p.MinutesPlayed, p.StartedInLineup))
            .ToList();
        var matchdaysWithPoints = await dbContext.PlayersWithPoints()
            .Where(p => p.PlayerId == playerId)
            .Select(p => p.Match!.MatchdayNumber)
            .ToListAsync(ct);
        if (stored.Count > 0 && matchdaysWithPoints.All(day => stored.Any(p => p.MatchdayNumber == day && p.MinutesPlayed > 0)))
        {
            return stored;
        }

        var key = $"player-performance:{competitionId}:{playerId}";
        if (cache.TryGetValue(key, out IReadOnlyList<MatchdayPoints>? cached) && cached is not null)
        {
            return cached;
        }

        if (marketValueHistory.KickbaseUnavailable)
        {
            return stored; // das Zeitlimit nicht noch einmal abwarten
        }

        try
        {
            var performance = PlayerPerformance.From(await kickbaseApiClient.GetPlayerPerformanceAsync(competitionId, playerId, ct));
            IReadOnlyList<MatchdayPoints> result = performance.Current is { } current
                ? [.. current.Matchdays.Select(m => new MatchdayPoints(m.Number, m.Points, m.MinutesPlayed, m.StartedInLineup))]
                : stored;
            cache.Set(key, result, TimeSpan.FromHours(1));
            return result;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Spieltagspunkte für Spieler {PlayerId} konnten nicht bei Kickbase geladen werden.", playerId);
            if (stored.Count > 0 && KickbaseApiClient.IsUnavailable(ex))
            {
                // Hängt Kickbase, soll nicht jedes Öffnen der Seite wieder das ganze Zeitlimit abwarten.
                cache.Set(key, (IReadOnlyList<MatchdayPoints>)stored, TimeSpan.FromMinutes(5));
            }

            return stored;
        }
    }
}
