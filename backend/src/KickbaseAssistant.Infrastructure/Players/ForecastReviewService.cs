using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

/// <param name="Minutes">Null, wenn er gespielt hat, Kickbase die Minuten aber noch nicht geliefert hat.</param>
public sealed record ReviewedForecast(
    string PlayerId, string PlayerName, string TeamId, string? TeamName, int Position, double ExpectedPoints, bool Played, int? Minutes, ForecastResult Result);

/// <summary>Stellt die gespeicherten Prognosen (<see cref="MatchForecast"/>) den echten Punkten beendeter Spiele gegenüber.</summary>
public class ForecastReviewService(AppDbContext dbContext)
{
    public async Task<IReadOnlyList<ReviewedForecast>> GetAsync(string competitionId, CancellationToken ct)
    {
        var forecasts = await dbContext.MatchForecasts
            .AsNoTracking()
            .Where(forecast => forecast.Match!.CompetitionId == competitionId && forecast.Match.Status == LiveMatchStatus.Finished)
            .Select(forecast => new
            {
                Forecast = forecast,
                forecast.Match!.MatchdayNumber,
                TeamName = forecast.TeamId == forecast.Match.HomeTeamId ? forecast.Match.HomeTeamName : forecast.Match.AwayTeamName,
                forecast.Player!.Name,
                forecast.Player.Position,
            })
            .ToListAsync(ct);
        if (forecasts.Count == 0 || !int.TryParse(competitionId, out var competition))
        {
            return [];
        }

        var playerIds = forecasts.Select(row => row.Forecast.PlayerId).Distinct().ToList();
        var season = LeagueSeasons.From(await dbContext.StoredSeasonsAsync(competition, ct), seasonHasStarted: true).Current;
        var appearances = (await dbContext.PlayerMatchdayPerformances
                .Where(row => playerIds.Contains(row.PlayerId) && row.SeasonId == season && row.MinutesPlayed > 0)
                .Select(row => new { row.PlayerId, row.MatchdayNumber, row.Points, row.MinutesPlayed, row.StartedInLineup })
                .ToListAsync(ct))
            .ToLookup(row => row.PlayerId);

        // Gleich nach dem Abpfiff stehen die Punkte nur in der Spielansicht, dort ohne Minuten.
        var livePoints = await dbContext.PlayersWithPoints()
            .Where(row => row.Match!.CompetitionId == competitionId && playerIds.Contains(row.PlayerId))
            .Select(row => new { row.MatchId, row.PlayerId, row.Points })
            .ToDictionaryAsync(row => (row.MatchId, row.PlayerId), row => row.Points, ct);

        return forecasts.ConvertAll(row =>
        {
            var forecast = row.Forecast;
            var appearance = appearances[forecast.PlayerId].FirstOrDefault(played => played.MatchdayNumber == row.MatchdayNumber);
            var isLive = livePoints.TryGetValue((forecast.MatchId, forecast.PlayerId), out var live);
            var before = appearances[forecast.PlayerId]
                .Where(played => played.MatchdayNumber < row.MatchdayNumber)
                .OrderByDescending(played => played.MatchdayNumber)
                .Take(ForecastQuality.SimpleAverageMatches)
                .ToList();
            var points = appearance?.Points ?? live;
            return new ReviewedForecast(
                forecast.PlayerId, row.Name, forecast.TeamId, row.TeamName, row.Position, forecast.ExpectedPoints,
                appearance is not null || isLive, appearance?.MinutesPlayed ?? (isLive ? null : 0),
                new ForecastResult(
                    row.MatchdayNumber, forecast.PointsIfLong, forecast.Low, forecast.High, forecast.LongChance, points,
                    appearance?.StartedInLineup ?? points >= PointsForecastService.LikelyLongFrom,
                    before.Count == 0 ? null : before.Average(played => played.Points)));
        });
    }
}
