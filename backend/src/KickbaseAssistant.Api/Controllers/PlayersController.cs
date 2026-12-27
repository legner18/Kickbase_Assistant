using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

[ApiController]
[Route("api")]
public class PlayersController(AppDbContext dbContext, PlayerMetricsService playerMetricsService, PointsForecastService forecastService) : ControllerBase
{
    /// <summary>Einträge im LigaInsider-Verlauf der Spielerseite (nach dem Zusammenfassen).</summary>
    private const int LineupHistoryEntries = 30;

    /// <summary>Gelesene Prognosen dafür; 30 Tage Aufbewahrung mal 3 Läufe am Tag passen hinein.</summary>
    private const int LineupHistoryRowsToScan = 500;

    [HttpGet("leagues/{leagueId}/squad")]
    public async Task<ActionResult> GetSquad(string leagueId, [FromQuery] string? managerId, CancellationToken ct)
    {
        var userId = User.UserId();
        var effectiveManagerId = managerId ?? userId;
        var startProbabilities = dbContext.CurrentStartProbabilities(DateTimeOffset.UtcNow);

        var players = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.ManagerId == effectiveManagerId)
            .Select(m => m.Player!)
            .OrderBy(p => p.Name)
            .Select(p => new
            {
                id = p.Id,
                name = p.Name,
                teamId = p.TeamId,
                teamName = p.TeamName,
                position = p.Position,
                marketValue = p.MarketValue,
                totalPoints = p.TotalPoints,
                averagePoints = p.AveragePoints,
                statusCode = p.StatusCode,
                lastSeenAt = p.LastSeenAt,
                latestLineupStatus = dbContext.LineupPredictions
                    .Where(l => l.PlayerId == p.Id)
                    .OrderByDescending(l => l.ScrapedAt)
                    .Select(l => (string?)l.Status.ToString())
                    .FirstOrDefault(),
                startProbability = startProbabilities
                    .Where(l => l.PlayerId == p.Id)
                    .Select(l => (int?)l.StartProbability)
                    .FirstOrDefault(),
                latestMarketValueChange = dbContext.MarketValueSnapshots
                    .Where(s => s.PlayerId == p.Id)
                    .OrderByDescending(s => s.Date)
                    .Select(s => (int?)s.MarketValueChange)
                    .FirstOrDefault(),
                sellScore = dbContext.SquadPlayerScores
                    .Where(r => r.LeagueId == leagueId && r.UserId == userId && r.PlayerId == p.Id)
                    .Select(r => (double?)r.OverallScore)
                    .FirstOrDefault(),
                sellMomentumScore = dbContext.SquadPlayerScores
                    .Where(r => r.LeagueId == leagueId && r.UserId == userId && r.PlayerId == p.Id)
                    .Select(r => (double?)r.MomentumScore)
                    .FirstOrDefault(),
                sellLineupScore = dbContext.SquadPlayerScores
                    .Where(r => r.LeagueId == leagueId && r.UserId == userId && r.PlayerId == p.Id)
                    .Select(r => (double?)r.LineupScore)
                    .FirstOrDefault(),
                sellFixtureScore = dbContext.SquadPlayerScores
                    .Where(r => r.LeagueId == leagueId && r.UserId == userId && r.PlayerId == p.Id)
                    .Select(r => (double?)r.FixtureScore)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        // Umbauplan: Kaufpreis darf als Info angezeigt werden, darf aber nirgends in eine
        // Entscheidung (Sortierung, Verkaufsplaner-Ziel) einfließen - reiner Anzeigewert.
        // Gilt nur der Kauf, der zum heutigen Besitz gehört (TransferLedger.FindAcquisitions):
        // nach Verkauf und Rückkauf nicht der alte Preis. purchasePrice bleibt der reine Kaufpreis,
        // acquisitionValue/profit zählen auch den Startwert zugeloster Spieler.
        var acquisitions = await dbContext.LoadAcquisitionsAsync(leagueId, effectiveManagerId, players.Select(p => p.id).ToList(), ct);

        return Ok(players.Select(p =>
        {
            var acquisition = acquisitions.GetValueOrDefault(p.id, new Acquisition(AcquisitionKind.Unknown, null, null));
            return new
            {
                p.id,
                p.name,
                p.teamId,
                p.teamName,
                p.position,
                p.marketValue,
                p.totalPoints,
                p.averagePoints,
                p.statusCode,
                p.lastSeenAt,
                p.latestLineupStatus,
                p.startProbability,
                p.latestMarketValueChange,
                p.sellScore,
                p.sellMomentumScore,
                p.sellLineupScore,
                p.sellFixtureScore,
                purchasePrice = acquisition.Kind == AcquisitionKind.Bought ? (int?)acquisition.Value : null,
                acquisitionValue = acquisition.Value,
                acquiredAt = acquisition.AcquiredAt,
                acquisitionKind = AcquisitionKindName(acquisition.Kind),
                profit = acquisition.ProfitAt(p.marketValue),
            };
        }).ToList());
    }

    /// <summary>"bought", "assigned", "unknown" oder "sold" - siehe <see cref="AcquisitionKind"/>.</summary>
    internal static string AcquisitionKindName(AcquisitionKind kind) => kind.ToString().ToLowerInvariant();

    [HttpGet("players/search")]
    public async Task<ActionResult> Search([FromQuery] string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
        {
            return Ok(Array.Empty<object>());
        }

        var term = q.Trim();
        var results = await dbContext.Players
            .Where(p => EF.Functions.ILike(p.Name, $"%{term}%"))
            .OrderByDescending(p => EF.Functions.ILike(p.Name, $"{term}%"))
            .ThenBy(p => p.Name)
            .Take(20)
            .Select(p => new
            {
                id = p.Id,
                name = p.Name,
                teamName = p.TeamName,
                position = p.Position,
                marketValue = p.MarketValue,
                totalPoints = p.TotalPoints,
            })
            .ToListAsync(ct);

        return Ok(results);
    }

    [HttpGet("players/value-ranking")]
    public async Task<ActionResult> GetValueRanking([FromQuery] int? position, CancellationToken ct)
    {
        // Preis pro Punkt = Marktwert / Gesamtpunkte - niedriger ist besser ("mehr Punkte fürs Geld").
        // Ein Mindestpunktestand (20) filtert Spieler mit kaum Einsätzen raus, bei denen ein einzelner
        // Punkt die Quote bedeutungslos verzerren würde.
        var query = dbContext.Players.Where(p => p.TotalPoints >= 20);
        if (position is > 0)
        {
            query = query.Where(p => p.Position == position);
        }

        var ranked = await query
            .OrderBy(p => (double)p.MarketValue / p.TotalPoints)
            .Take(100)
            .Select(p => new
            {
                id = p.Id,
                name = p.Name,
                teamName = p.TeamName,
                position = p.Position,
                marketValue = p.MarketValue,
                totalPoints = p.TotalPoints,
                averagePoints = p.AveragePoints,
                pricePerPoint = (double)p.MarketValue / p.TotalPoints,
            })
            .ToListAsync(ct);

        var fairValues = await playerMetricsService.ComputeFairValuesAsync(ct);

        var ranking = ranked.Select(p =>
        {
            var fairValue = fairValues.GetValueOrDefault(p.id);
            return new
            {
                p.id,
                p.name,
                p.teamName,
                p.position,
                p.marketValue,
                p.totalPoints,
                p.averagePoints,
                p.pricePerPoint,
                pointsPerMillion = p.marketValue > 0 ? p.averagePoints / (p.marketValue / 1_000_000.0) : 0,
                fairValue,
                fairValueDeltaPercent = p.marketValue > 0 ? (fairValue - p.marketValue) / p.marketValue * 100 : 0,
            };
        });

        return Ok(ranking);
    }

    [HttpGet("players/{id}/comparables")]
    public async Task<ActionResult> GetComparables(string id, CancellationToken ct)
    {
        var player = await dbContext.Players.FindAsync([id], ct);
        if (player is null)
        {
            return NotFound();
        }

        var samePosition = dbContext.Players.Where(p => p.Position == player.Position && p.Id != id);

        var similarByValue = await samePosition
            .OrderBy(p => Math.Abs(p.MarketValue - player.MarketValue))
            .Take(5)
            .Select(p => new { id = p.Id, name = p.Name, teamName = p.TeamName, marketValue = p.MarketValue, totalPoints = p.TotalPoints, averagePoints = p.AveragePoints })
            .ToListAsync(ct);

        var similarByPoints = await samePosition
            .OrderBy(p => Math.Abs(p.TotalPoints - player.TotalPoints))
            .Take(5)
            .Select(p => new { id = p.Id, name = p.Name, teamName = p.TeamName, marketValue = p.MarketValue, totalPoints = p.TotalPoints, averagePoints = p.AveragePoints })
            .ToListAsync(ct);

        return Ok(new { similarByValue, similarByPoints });
    }

    [HttpGet("players/{id}")]
    public async Task<ActionResult> GetDetail(string id, CancellationToken ct)
    {
        var userId = User.UserId();
        var player = await dbContext.Players.FindAsync([id], ct);
        if (player is null)
        {
            return NotFound();
        }

        var currentStartProbability = await dbContext.CurrentStartProbabilities(DateTimeOffset.UtcNow)
            .Where(l => l.PlayerId == id)
            .Select(l => new { l.StartProbability, l.ScrapedAt })
            .FirstOrDefaultAsync(ct);

        // Der Scraper schreibt mehrmals täglich; gleiche Folgen zusammenfassen, damit der Verlauf
        // die Wechsel zeigt (je Eintrag der Zeitpunkt, seit dem der Stand gilt).
        var lineupRows = await dbContext.LineupPredictions
            .Where(l => l.PlayerId == id)
            .OrderByDescending(l => l.ScrapedAt)
            .Take(LineupHistoryRowsToScan)
            .Select(l => new { status = l.Status.ToString(), startProbability = (int?)l.StartProbability, scrapedAt = l.ScrapedAt, source = l.Source })
            .ToListAsync(ct);
        var lineupHistory = LineupHistory.CollapseRuns(lineupRows, row => (row.status, row.startProbability), LineupHistoryEntries);

        var sellAlerts = await dbContext.SellAlerts
            .Where(a => a.PlayerId == id && a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new { signal = a.Signal.ToString(), reason = a.Reason, createdAt = a.CreatedAt, acknowledged = a.Acknowledged })
            .ToListAsync(ct);

        var owners = await dbContext.SquadMemberships
            .Where(m => m.PlayerId == id && dbContext.Leagues.Any(l => l.Id == m.LeagueId && l.IsActive && dbContext.LeagueMembers.Any(lm => lm.LeagueId == l.Id && lm.UserId == userId && lm.IsActive)))
            .Select(m => new { m.LeagueId, m.ManagerId, m.ManagerName })
            .ToListAsync(ct);

        var upcomingFixtures = await dbContext.UpcomingFixtures(player.CompetitionId.ToString())
            .Where(f => f.TeamId == player.TeamId)
            .OrderBy(f => f.MatchdayNumber)
            .Select(f => new
            {
                matchdayNumber = f.MatchdayNumber,
                opponentTeamId = f.OpponentTeamId,
                opponentTeamName = f.OpponentTeamName,
                isHome = f.IsHome,
                difficultyTier = f.DifficultyTier,
            })
            .ToListAsync(ct);

        var fairValues = await playerMetricsService.ComputeFairValuesAsync(ct);
        var fairValue = fairValues.GetValueOrDefault(player.Id);
        var matchdayMetrics = await playerMetricsService.ComputeMatchdayMetricsAsync(player.Id, ct);

        // Umbauplan "MW-Prognose 22 Uhr": gewichteter Trend der letzten 5 Tage, siehe
        // MarketValuePredictor - bewusst kein ML, nur ein einfaches, erklärbares Modell.
        var predictedChangePercent = await playerMetricsService.ComputePredictedChangePercentAsync(player.Id, ct);
        var predictedNextValue = MarketValuePredictor.PredictNextValue(player.MarketValue, predictedChangePercent);

        var forecast = (await forecastService.ForecastAsync([player.Id], ct))[player.Id];

        var marketListingHistory = await dbContext.MarketListingHistories
            .Where(h => h.PlayerId == id && dbContext.Leagues.Any(l => l.Id == h.LeagueId && l.IsActive && dbContext.LeagueMembers.Any(lm => lm.LeagueId == l.Id && lm.UserId == userId && lm.IsActive)))
            .OrderByDescending(h => h.ListedAt)
            .Take(10)
            .Select(h => new { h.LeagueId, h.ListedAt, h.RemovedAt, h.Price, outcome = h.Outcome.ToString() })
            .ToListAsync(ct);

        // Umbauplan "Besitzer-Verlauf je Spieler": Kette Kickbase -> ManagerA (4 Tage) -> ... - pro
        // Liga eigenständig, da Kader-Ökonomien zwischen Ligen unabhängig sind.
        var transferHistory = await dbContext.LeagueTransfers
            .Where(t => t.PlayerId == id && dbContext.Leagues.Any(l => l.Id == t.LeagueId && l.IsActive && dbContext.LeagueMembers.Any(lm => lm.LeagueId == l.Id && lm.UserId == userId && lm.IsActive)))
            .OrderBy(t => t.OccurredAt)
            .Select(t => new { t.LeagueId, t.ManagerName, t.Type, t.Price, t.OccurredAt })
            .ToListAsync(ct);
        var leagueNames = await dbContext.Leagues
            .Where(l => transferHistory.Select(t => t.LeagueId).Distinct().Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        var ownershipHistory = transferHistory
            .GroupBy(t => t.LeagueId)
            .Select(g =>
            {
                var chain = g.OrderBy(t => t.OccurredAt).ToList();
                var entries = chain.Select((t, i) =>
                {
                    DateTimeOffset? heldUntil = i + 1 < chain.Count ? chain[i + 1].OccurredAt : null;
                    return new
                    {
                        managerName = t.ManagerName,
                        type = t.Type.ToString(),
                        price = t.Price,
                        occurredAt = t.OccurredAt,
                        heldDays = heldUntil.HasValue ? (int?)(heldUntil.Value - t.OccurredAt).TotalDays : null,
                    };
                });
                return new { leagueId = g.Key, leagueName = leagueNames.GetValueOrDefault(g.Key, g.Key), chain = entries };
            })
            .ToList();

        var competitionKey = player.CompetitionId.ToString();
        var nextMatch = await dbContext.LiveMatches
            .Where(match => match.CompetitionId == competitionKey
                && (match.HomeTeamId == player.TeamId || match.AwayTeamId == player.TeamId)
                && match.Status != LiveMatchStatus.Finished)
            .OrderBy(match => match.KickoffAt)
            .FirstOrDefaultAsync(ct);
        var nextMatchOdds = nextMatch is null
            ? null
            : await dbContext.MatchOdds.FirstOrDefaultAsync(odds => odds.MatchId == nextMatch.Id, ct);

        return Ok(new
        {
            id = player.Id,
            name = player.Name,
            teamId = player.TeamId,
            teamName = player.TeamName,
            position = player.Position,
            marketValue = player.MarketValue,
            totalPoints = player.TotalPoints,
            averagePoints = player.AveragePoints,
            statusCode = player.StatusCode,
            lastSeenAt = player.LastSeenAt,
            nextMatch = nextMatch is null
                ? null
                : new
                {
                    matchdayNumber = nextMatch.MatchdayNumber,
                    kickoffAt = nextMatch.KickoffAt,
                    isHome = nextMatch.HomeTeamId == player.TeamId,
                    opponentTeamName = nextMatch.HomeTeamId == player.TeamId ? nextMatch.AwayTeamName : nextMatch.HomeTeamName,
                    opponentTeamSymbol = nextMatch.HomeTeamId == player.TeamId ? nextMatch.AwayTeamSymbol : nextMatch.HomeTeamSymbol,
                    odds = nextMatchOdds is null ? null : MatchdayController.MapOdds(nextMatchOdds),
                },
            fairValue,
            fairValueDeltaPercent = player.MarketValue > 0 ? (fairValue - player.MarketValue) / player.MarketValue * 100 : 0,
            pointsPerMillion = player.MarketValue > 0 ? player.AveragePoints / (player.MarketValue / 1_000_000.0) : 0,
            medianPoints = matchdayMetrics?.MedianPoints,
            startingXiQuota = matchdayMetrics?.StartingXiQuota,
            pointsPerMinute = matchdayMetrics?.PointsPerMinute,
            startProbability = (int?)currentStartProbability?.StartProbability,
            startProbabilityAt = currentStartProbability?.ScrapedAt,
            ligaInsiderLineupUrl = LigaInsiderTeamMap.TeamPageUrl(player.TeamName),
            lineupHistory,
            sellAlerts,
            owners,
            upcomingFixtures,
            marketListingHistory,
            ownershipHistory,
            predictedChangePercent,
            predictedNextValue,
            forecast = ForecastResponse.From(forecast),
        });
    }

    [HttpGet("players/{id}/market-value-history")]
    public async Task<ActionResult> GetMarketValueHistory(string id, CancellationToken ct)
    {
        var history = await dbContext.MarketValueSnapshots
            .Where(s => s.PlayerId == id)
            .OrderBy(s => s.Date)
            .Select(s => new { date = s.Date, marketValue = s.MarketValue, change = s.MarketValueChange })
            .ToListAsync(ct);

        return Ok(history);
    }
}
