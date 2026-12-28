using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Hält die Punkte-Prognosen fest, bevor ein Spiel beginnt (<see cref="MatchForecast"/>): einmal am Tag
/// davor, dann kurz vor dem Anpfiff immer wieder, damit auch die offizielle Startelf noch zählt. Nach dem
/// Anpfiff ändert sich nichts mehr. Kickbase wird nicht aufgerufen.
/// </summary>
public class ForecastHistoryService(
    AppDbContext dbContext, PointsForecastService forecastService, TimeProvider timeProvider, ILogger<ForecastHistoryService> logger)
{
    /// <summary>Ab hier gibt es eine erste Fassung, falls der Worker kurz vor dem Spiel ausfällt.</summary>
    private static readonly TimeSpan FirstVersion = TimeSpan.FromHours(24);

    /// <summary>Ab hier wird sie bei jedem Lauf erneuert; die Startelf erscheint rund eine Stunde vorher.</summary>
    private static readonly TimeSpan Refreshed = TimeSpan.FromMinutes(90);

    /// <summary>Wer so lange in keinem Vereinskader mehr stand, hat die Liga verlassen (wie beim Dreamteam).</summary>
    private static readonly TimeSpan StillInLeague = TimeSpan.FromDays(14);

    public async Task SaveUpcomingAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var upcoming = await dbContext.LiveMatches
            .Where(match => match.Status == LiveMatchStatus.NotStarted && match.KickoffAt > now && match.KickoffAt <= now + FirstVersion)
            .Select(match => new
            {
                match.Id,
                match.CompetitionId,
                match.MatchdayNumber,
                match.KickoffAt,
                match.HomeTeamId,
                match.AwayTeamId,
                IsSaved = dbContext.MatchForecasts.Any(forecast => forecast.MatchId == match.Id),
            })
            .ToListAsync(ct);
        var due = upcoming.Where(match => !match.IsSaved || match.KickoffAt <= now + Refreshed).ToList();

        var saved = 0;
        foreach (var matchday in due.GroupBy(match => (match.CompetitionId, match.MatchdayNumber)))
        {
            if (!int.TryParse(matchday.Key.CompetitionId, out var competitionId))
            {
                continue;
            }

            var matchIdByTeam = matchday
                .SelectMany(match => new[] { (TeamId: match.HomeTeamId, match.Id), (TeamId: match.AwayTeamId, match.Id) })
                .ToDictionary(team => team.TeamId, team => team.Id);
            var seenSince = now - StillInLeague;
            var teamByPlayer = await dbContext.Players
                .Where(player => player.CompetitionId == competitionId && matchIdByTeam.Keys.Contains(player.TeamId) && player.LastSeenAt >= seenSince)
                .ToDictionaryAsync(player => player.Id, player => player.TeamId, ct);
            var forecasts = await forecastService.ForecastAsync(teamByPlayer.Keys, ct, matchday.Key.MatchdayNumber);

            var matchIds = matchIdByTeam.Values.Distinct().ToList();
            var stored = await dbContext.MatchForecasts
                .Where(forecast => matchIds.Contains(forecast.MatchId))
                .ToDictionaryAsync(forecast => (forecast.MatchId, forecast.PlayerId), ct);
            foreach (var (playerId, forecast) in forecasts)
            {
                var teamId = teamByPlayer[playerId];
                var matchId = matchIdByTeam[teamId];
                if (!stored.TryGetValue((matchId, playerId), out var row))
                {
                    row = new MatchForecast { MatchId = matchId, PlayerId = playerId, TeamId = teamId };
                    dbContext.MatchForecasts.Add(row);
                }

                row.TeamId = teamId;
                row.ExpectedPoints = Math.Round(forecast.Points.Expected, 1);
                row.PointsIfLong = Math.Round(forecast.Points.PointsIfLong, 1);
                row.Low = forecast.Points.Low;
                row.High = forecast.Points.High;
                row.LongChance = Math.Round(forecast.Points.Chance.Long, 3);
                row.ShortChance = Math.Round(forecast.Points.Chance.Short, 3);
                row.ForecastAt = now;
                saved++;
            }
        }

        if (saved > 0)
        {
            await dbContext.SaveChangesAsync(ct);
            logger.LogInformation("Prognosen festgehalten: {Players} Spieler in {Matches} Spiel(en).", saved, due.Count);
        }
    }
}
