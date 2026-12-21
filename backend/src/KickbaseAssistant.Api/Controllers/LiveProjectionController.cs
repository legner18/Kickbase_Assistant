using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Phase 5 "Live-Hochrechnung": Punkte des laufenden Spieltags je Manager, hochgerechnet bis
/// Spielende (Modell siehe <see cref="LiveProjectionCalculator"/>), mit Hochrechnungs-Platz für
/// Spieltag und Saison und der Aufstellung jedes Managers. Liest nur, was der Worker schon in der
/// DB abgelegt hat - kein Kickbase-Aufruf.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/live-projection")]
public class LiveProjectionController(AppDbContext dbContext) : ControllerBase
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

        var matchdayNumber = await dbContext.LiveManagerScores
            .Where(score => score.LeagueId == leagueId)
            .MaxAsync(score => (int?)score.MatchdayNumber, ct);
        if (matchdayNumber is null)
        {
            return Ok(new { matchday = (int?)null, updatedAt = (DateTimeOffset?)null, managers = Array.Empty<object>() });
        }

        var scores = await dbContext.LiveManagerScores
            .Include(score => score.Players)
            .Where(score => score.LeagueId == leagueId && score.MatchdayNumber == matchdayNumber)
            .ToListAsync(ct);

        var lineupRows = scores.SelectMany(score => score.Players).Where(player => player.InLineup).ToList();
        var playerIds = lineupRows.Select(player => player.PlayerId).Distinct().ToList();
        var matchIds = lineupRows
            .Where(player => player.MatchId is not null)
            .Select(player => player.MatchId!)
            .Distinct()
            .ToList();

        var matchesById = await dbContext.LiveMatches
            .Where(match => matchIds.Contains(match.Id))
            .ToDictionaryAsync(match => match.Id, ct);
        var livePlayersByKey = (await dbContext.LiveMatchPlayers
                .Where(player => matchIds.Contains(player.MatchId) && playerIds.Contains(player.PlayerId))
                .Select(player => new { player.MatchId, player.PlayerId, player.Points, player.EventKeys, HasTimeline = player.TimelineFetchedAt != null })
                .ToListAsync(ct))
            .ToDictionary(player => (player.MatchId, player.PlayerId));
        var sendingOffs = await dbContext.SendingOffsAsync(matchIds, ct);
        var knownPlayers = await dbContext.Players
            .Where(player => playerIds.Contains(player.Id))
            .Select(player => new
            {
                player.Id,
                player.Position,
                player.TeamName,
                player.AveragePoints,
                player.StatusCode,
                LatestLineupStatus = dbContext.LineupPredictions
                    .Where(prediction => prediction.PlayerId == player.Id)
                    .OrderByDescending(prediction => prediction.ScrapedAt)
                    .Select(prediction => (LineupStatus?)prediction.Status)
                    .FirstOrDefault(),
            })
            .ToDictionaryAsync(player => player.Id, ct);
        var now = DateTimeOffset.UtcNow;

        var managers = scores
            .Select(score =>
            {
                var players = score.Players
                    .Where(player => player.InLineup)
                    .Select(player =>
                    {
                        var match = player.MatchId is not null ? matchesById.GetValueOrDefault(player.MatchId) : null;
                        var known = knownPlayers.GetValueOrDefault(player.PlayerId);
                        var live = match is null ? null : livePlayersByKey.GetValueOrDefault((match.Id, player.PlayerId));
                        double? startProbability = known?.LatestLineupStatus is { } lineupStatus
                            ? LineupOptimizer.StartProbability(lineupStatus.ToString())
                            : null;
                        var playedMinutes = match?.Status == LiveMatchStatus.Live
                            ? LiveProjectionCalculator.PlayedMinutes(match.Minute, match.KickoffAt, now)
                            : 0;
                        var projection = LiveProjectionCalculator.ProjectPlayer(new LivePlayerInput(
                            match?.Status,
                            playedMinutes,
                            live?.Points,
                            known?.AveragePoints ?? 0,
                            startProbability,
                            known?.StatusCode == PlayerStatus.Verletzt));
                        var isHome = match?.HomeTeamId == player.TeamId;

                        return new
                        {
                            Projection = projection,
                            Response = new
                            {
                                playerId = player.PlayerId,
                                playerName = player.PlayerName,
                                position = known?.Position,
                                teamName = known?.TeamName ?? (isHome ? match?.HomeTeamName : match?.AwayTeamName),
                                hasDetail = known is not null,
                                state = projection.State,
                                points = projection.Points,
                                expectedRemaining = Math.Round(projection.ExpectedRemaining, 1),
                                projectedPoints = projection.ProjectedPoints,
                                averagePoints = known?.AveragePoints,
                                eventKeys = live?.EventKeys ?? [],
                                sentOff = match is not null && sendingOffs.TryGetValue((match.Id, player.PlayerId), out var sentOff)
                                    ? sentOff
                                    : (SendingOff?)null,
                                hasTimeline = live?.HasTimeline ?? false,
                                startProbability,
                                match = match is null
                                    ? null
                                    : new
                                    {
                                        matchId = match.Id,
                                        status = match.Status,
                                        minute = match.Minute,
                                        playedMinutes = match.Status == LiveMatchStatus.Live ? playedMinutes : (int?)null,
                                        kickoffAt = match.KickoffAt,
                                        opponent = isHome
                                            ? match.AwayTeamName ?? match.AwayTeamSymbol
                                            : match.HomeTeamName ?? match.HomeTeamSymbol,
                                        isHome,
                                    },
                            },
                        };
                    })
                    .OrderBy(player => StateOrder(player.Projection.State))
                    .ThenByDescending(player => player.Projection.ProjectedPoints)
                    .ThenBy(player => player.Response.playerName)
                    .ToList();

                var total = LiveProjectionCalculator.ProjectManager(
                    players.Select(player => player.Projection), score.PointsCounted, score.Points);
                var states = players.Select(player => player.Projection.State).ToList();
                return new
                {
                    Score = score,
                    Total = total,
                    // Kickbase zählt die laufenden Spieltagspunkte schon in die Gesamtpunkte (siehe
                    // Live-Tab "Gesamtpunkte immer aktuell") - hochgerechnet kommt nur die Differenz dazu.
                    ProjectedSeasonPoints = score.SeasonPoints + total.ProjectedPoints - total.Points,
                    Players = players.Select(player => player.Response).ToList(),
                    LiveCount = states.Count(state => state == LivePlayerState.Running),
                    OpenCount = states.Count(state => state == LivePlayerState.NotStarted),
                };
            })
            .ToList();

        var matchdayRanks = LiveProjectionCalculator.Ranks(managers.Select(manager => manager.Total.Points).ToList());
        var projectedMatchdayRanks = LiveProjectionCalculator.Ranks(managers.Select(manager => manager.Total.ProjectedPoints).ToList());
        var projectedSeasonRanks = LiveProjectionCalculator.Ranks(managers.Select(manager => manager.ProjectedSeasonPoints).ToList());

        return Ok(new
        {
            matchday = matchdayNumber,
            updatedAt = scores.Max(score => score.UpdatedAt),
            managers = managers
                .Select((manager, index) => new
                {
                    managerId = manager.Score.ManagerId,
                    managerName = manager.Score.ManagerName,
                    isMe = manager.Score.ManagerId == userId,
                    pointsCounted = manager.Score.PointsCounted,
                    points = manager.Total.Points,
                    projectedPoints = manager.Total.ProjectedPoints,
                    matchdayRank = matchdayRanks[index],
                    projectedMatchdayRank = projectedMatchdayRanks[index],
                    seasonPoints = manager.Score.SeasonPoints,
                    seasonRank = manager.Score.SeasonRank,
                    projectedSeasonPoints = manager.ProjectedSeasonPoints,
                    projectedSeasonRank = projectedSeasonRanks[index],
                    lineupCount = manager.Players.Count,
                    liveCount = manager.LiveCount,
                    openCount = manager.OpenCount,
                    players = manager.Players,
                })
                .OrderBy(manager => manager.projectedMatchdayRank)
                .ThenBy(manager => manager.matchdayRank)
                .ThenBy(manager => manager.managerName),
        });
    }

    /// <summary>Laufende Spiele oben, dann offene, dann fertige; Nicht-Spieler ans Ende.</summary>
    private static int StateOrder(LivePlayerState state) => state switch
    {
        LivePlayerState.Running => 0,
        LivePlayerState.NotStarted => 1,
        LivePlayerState.Finished => 2,
        LivePlayerState.NotPlaying => 3,
        _ => 4,
    };
}
