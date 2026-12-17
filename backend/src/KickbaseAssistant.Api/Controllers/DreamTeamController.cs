using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Phase 5 "Dreamteam": beste Elf aus allen Bundesliga-Spielern der Liga-Competition innerhalb
/// eines Budgets (DreamTeamOptimizer) und die Suche nach Ersatz je Position. Reines
/// Planungswerkzeug - liest nur die DB, schreibt nichts und ruft Kickbase nicht auf.
///
/// Die Spieler kommen aus der Players-Tabelle, die BundesligaMarketValueJob täglich mit allen
/// Bundesliga-Kadern füllt. Wer dort länger als <see cref="StaleAfterDays"/> Tage nicht mehr
/// auftaucht (Wechsel ins Ausland, Karriereende), fällt raus.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/dreamteam")]
public class DreamTeamController(AppDbContext dbContext) : ControllerBase
{
    private const string DefaultFormation = "4-4-2";
    private const int StaleAfterDays = 14;
    private const int DefaultCandidateLimit = 50;
    private const int MaxCandidateLimit = 200;

    [HttpGet]
    public async Task<ActionResult> Get(
        string leagueId,
        [FromQuery] string? formation,
        [FromQuery] long? budget,
        [FromQuery] bool includeInjured,
        CancellationToken ct)
    {
        var league = await dbContext.Leagues.FindAsync([leagueId], ct);
        if (league is null)
        {
            return NotFound();
        }

        if (!DreamTeamOptimizer.TryParseFormation(formation ?? DefaultFormation, out var chosenFormation))
        {
            return BadRequest(new { error = $"Unbekannte Formation „{formation}“." });
        }

        if (budget is < 0)
        {
            return BadRequest(new { error = "Das Budget darf nicht negativ sein." });
        }

        var userId = User.UserId();
        var pool = await LoadPoolAsync(leagueId, league.CompetitionId, userId, ct);
        var byId = pool.ToDictionary(player => player.PlayerId);

        var candidates = pool
            .Where(player => includeInjured || player.Status == PlayerStatus.Fit)
            .Select(player => new DreamTeamCandidate(player.PlayerId, player.Position, player.MarketValue, player.ExpectedPoints))
            .ToList();
        var result = DreamTeamOptimizer.FindBest(candidates, chosenFormation, budget);

        var ownSquadValue = await dbContext.SquadMemberships
            .Where(membership => membership.LeagueId == leagueId && membership.ManagerId == userId)
            .SumAsync(membership => (long)membership.Player!.MarketValue, ct);
        var ownBalance = await dbContext.LeagueBalanceStatuses
            .Where(status => status.LeagueId == leagueId && status.UserId == userId)
            .Select(status => (double?)status.Balance)
            .FirstOrDefaultAsync(ct);

        string? message = null;
        if (result is null)
        {
            message = pool.Count == 0
                ? "Noch keine Bundesliga-Spieler gespeichert – der Server lädt sie einmal am Tag."
                : budget is null
                    ? $"Für {chosenFormation} gibt es nicht genug fitte Spieler."
                    : $"Mit diesem Budget lässt sich keine {chosenFormation}-Elf zusammenstellen.";
        }

        return Ok(new
        {
            formation = chosenFormation.ToString(),
            formations = LineupOptimizer.StandardFormations.Select(f => f.ToString()),
            budget,
            includeInjured,
            players = result?.Players.Select(candidate => byId[candidate.PlayerId]) ?? Enumerable.Empty<DreamTeamPlayer>(),
            totalMarketValue = result?.TotalMarketValue ?? 0,
            totalExpectedPoints = result?.TotalExpectedPoints ?? 0,
            candidateCount = candidates.Count,
            ownSquadValue,
            ownBalance,
            ownBudget = ownBalance is { } balance ? (long?)Math.Round(ownSquadValue + balance) : null,
            message,
        });
    }

    /// <summary>Ersatz für einen Platz: alle Spieler der Position, beste erwartete Punkte zuerst.</summary>
    [HttpGet("candidates")]
    public async Task<ActionResult> GetCandidates(
        string leagueId,
        [FromQuery] int position,
        [FromQuery] string? query,
        [FromQuery] int? limit,
        CancellationToken ct)
    {
        var league = await dbContext.Leagues.FindAsync([leagueId], ct);
        if (league is null)
        {
            return NotFound();
        }

        if (position is < 1 or > 4)
        {
            return BadRequest(new { error = "Position muss zwischen 1 (Torwart) und 4 (Sturm) liegen." });
        }

        var pool = await LoadPoolAsync(leagueId, league.CompetitionId, User.UserId(), ct);
        var search = query?.Trim() ?? string.Empty;
        var take = Math.Clamp(limit ?? DefaultCandidateLimit, 1, MaxCandidateLimit);

        return Ok(pool
            .Where(player => player.Position == position)
            .Where(player => search.Length == 0
                || player.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || (player.TeamName ?? string.Empty).Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(player => player.ExpectedPoints)
            .ThenBy(player => player.MarketValue)
            .Take(take)
            .ToList());
    }

    public sealed record DreamTeamPlayer(
        string PlayerId,
        string Name,
        int Position,
        string? TeamName,
        int MarketValue,
        double ExpectedPoints,
        double FormPoints,
        double StartProbability,
        int AveragePoints,
        int Status,
        bool OwnedByMe,
        string? OwnerName);

    /// <summary>
    /// Alle aktuellen Bundesliga-Spieler der Competition mit erwarteten Punkten - gleiche Rechnung
    /// wie der Aufstellungs-Optimierer (Ø letzte 5 gespielte Spieltage × LigaInsider-
    /// Startwahrscheinlichkeit), aber gesammelt in wenigen Abfragen statt einer je Spieler.
    /// </summary>
    private async Task<List<DreamTeamPlayer>> LoadPoolAsync(string leagueId, string competitionId, string userId, CancellationToken ct)
    {
        var competitionNumber = int.TryParse(competitionId, out var parsed) ? parsed : 0;
        var competitionPlayers = dbContext.Players
            .Where(player => player.CompetitionId == competitionNumber && player.Position >= 1 && player.Position <= 4);

        var newestSeen = await competitionPlayers.MaxAsync(player => (DateTimeOffset?)player.LastSeenAt, ct);
        if (newestSeen is null)
        {
            return [];
        }

        var seenSince = newestSeen.Value.AddDays(-StaleAfterDays);
        var players = await competitionPlayers
            .Where(player => player.LastSeenAt >= seenSince)
            .Select(player => new
            {
                player.Id,
                player.Name,
                player.Position,
                player.TeamName,
                player.MarketValue,
                player.AveragePoints,
                player.StatusCode,
            })
            .ToListAsync(ct);

        var seasonsByPlayer = await dbContext.PlayerMatchdayPerformances
            .Where(performance => performance.Player!.CompetitionId == competitionNumber)
            .Select(performance => new { performance.PlayerId, performance.SeasonId })
            .Distinct()
            .ToListAsync(ct);
        var currentSeasonByPlayer = seasonsByPlayer
            .GroupBy(row => row.PlayerId)
            .ToDictionary(group => group.Key, group => DreamTeamOptimizer.CurrentSeasonId(group.Select(row => row.SeasonId))!);
        var currentSeasonIds = currentSeasonByPlayer.Values.Distinct().ToList();

        var playedMatchdays = await dbContext.PlayerMatchdayPerformances
            .Where(performance => performance.Player!.CompetitionId == competitionNumber
                && performance.MinutesPlayed > 0
                && currentSeasonIds.Contains(performance.SeasonId))
            .Select(performance => new
            {
                performance.PlayerId,
                performance.SeasonId,
                performance.MatchdayNumber,
                performance.Points,
                performance.MinutesPlayed,
            })
            .ToListAsync(ct);
        var matchdaysByPlayer = playedMatchdays
            .Where(row => currentSeasonByPlayer.GetValueOrDefault(row.PlayerId) == row.SeasonId)
            .GroupBy(row => row.PlayerId)
            .ToDictionary(group => group.Key, group => group.Select(row => (row.MatchdayNumber, row.Points, row.MinutesPlayed)).ToList());

        var latestLineupStatus = (await dbContext.LineupPredictions
                .Where(prediction => prediction.Player!.CompetitionId == competitionNumber)
                .GroupBy(prediction => prediction.PlayerId)
                .Select(group => new
                {
                    PlayerId = group.Key,
                    group.OrderByDescending(prediction => prediction.ScrapedAt).First().Status,
                })
                .ToListAsync(ct))
            .ToDictionary(row => row.PlayerId, row => (string?)row.Status.ToString());

        var owners = (await dbContext.SquadMemberships
                .Where(membership => membership.LeagueId == leagueId)
                .Select(membership => new { membership.PlayerId, membership.ManagerId, membership.ManagerName })
                .ToListAsync(ct))
            .GroupBy(membership => membership.PlayerId)
            .ToDictionary(group => group.Key, group => group.First());

        return [.. players.Select(player =>
        {
            var formPoints = DreamTeamOptimizer.FormPoints(matchdaysByPlayer.GetValueOrDefault(player.Id) ?? [], player.AveragePoints);
            var lineupStatus = latestLineupStatus.GetValueOrDefault(player.Id);
            var owner = owners.GetValueOrDefault(player.Id);
            return new DreamTeamPlayer(
                player.Id,
                player.Name,
                player.Position,
                player.TeamName,
                player.MarketValue,
                Math.Round(DreamTeamOptimizer.ExpectedPoints(formPoints, lineupStatus), 1),
                Math.Round(formPoints, 1),
                LineupOptimizer.StartProbability(lineupStatus),
                player.AveragePoints,
                player.StatusCode,
                owner?.ManagerId == userId,
                owner is not null && owner.ManagerId != userId ? owner.ManagerName : null);
        })];
    }
}
