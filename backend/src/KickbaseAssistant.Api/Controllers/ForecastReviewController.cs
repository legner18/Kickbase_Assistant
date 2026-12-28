using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>Wie gut die Punkte-Prognose an den vergangenen Spieltagen war.</summary>
[ApiController]
[Route("api/leagues/{leagueId}/forecast-review")]
public class ForecastReviewController(AppDbContext dbContext, ForecastReviewService reviewService) : ControllerBase
{
    /// <summary>Wer nicht gespielt hat, steht nur in der Liste, wenn man mit ihm rechnen durfte.</summary>
    private const double WasExpectedFrom = 0.5;

    /// <param name="Matchday">Der gezeigte Spieltag; null, solange es noch nichts zu vergleichen gibt.</param>
    /// <param name="Matchdays">Alle auswertbaren Spieltage, der neueste zuerst.</param>
    /// <param name="Overall">Über alle Spieltage zusammen.</param>
    public sealed record Review(
        int? Matchday, IReadOnlyList<MatchdayQuality> Matchdays, ForecastQuality Overall, IReadOnlyList<PlayerReview> Players);

    public sealed record MatchdayQuality(int MatchdayNumber, ForecastQuality Quality);

    /// <param name="Played">Hat gespielt, egal wie lange.</param>
    /// <param name="PlayedLong">Mindestens 60 Minuten: Nur dann zählt der Vergleich mit <paramref name="PointsIfPlaying"/>.</param>
    public sealed record PlayerReview(
        string PlayerId,
        string PlayerName,
        string TeamId,
        string? TeamName,
        int Position,
        bool IsMine,
        double ExpectedPoints,
        double PointsIfPlaying,
        int Low,
        int High,
        double StartProbability,
        int Points,
        int? Minutes,
        bool Played,
        bool PlayedLong,
        bool InRange);

    [HttpGet]
    public async Task<ActionResult<Review>> Get(string leagueId, CancellationToken ct, int? matchday = null)
    {
        var competitionId = await dbContext.Leagues.Where(league => league.Id == leagueId).Select(league => league.CompetitionId).FirstOrDefaultAsync(ct);
        var forecasts = competitionId is null ? [] : await reviewService.GetAsync(competitionId, ct);
        var matchdays = forecasts
            .GroupBy(forecast => forecast.Result.MatchdayNumber)
            .OrderByDescending(rows => rows.Key)
            .Select(rows => new MatchdayQuality(rows.Key, ForecastQuality.From([.. rows.Select(row => row.Result)])))
            .ToList();
        var shown = matchdays.Find(row => row.MatchdayNumber == matchday) ?? matchdays.FirstOrDefault();

        var userId = User.UserId();
        var mine = await dbContext.SquadMemberships
            .Where(member => member.LeagueId == leagueId && member.ManagerId == userId)
            .Select(member => member.PlayerId)
            .ToHashSetAsync(ct);

        return new Review(
            shown?.MatchdayNumber,
            matchdays,
            ForecastQuality.From([.. forecasts.Select(forecast => forecast.Result)]),
            [.. forecasts
                .Where(forecast => forecast.Result.MatchdayNumber == shown?.MatchdayNumber
                    && (forecast.Played || mine.Contains(forecast.PlayerId) || forecast.Result.LongChance >= WasExpectedFrom))
                .OrderByDescending(forecast => forecast.Result.Points)
                .Select(forecast => ToPlayer(forecast, mine.Contains(forecast.PlayerId)))]);
    }

    private static PlayerReview ToPlayer(ReviewedForecast forecast, bool isMine) => new(
        forecast.PlayerId, forecast.PlayerName, forecast.TeamId, forecast.TeamName, forecast.Position, isMine,
        forecast.ExpectedPoints, forecast.Result.PointsIfLong, forecast.Result.Low, forecast.Result.High, forecast.Result.LongChance,
        forecast.Result.Points, forecast.Minutes, forecast.Played, forecast.Result.PlayedLong, forecast.Result.InRange);
}
