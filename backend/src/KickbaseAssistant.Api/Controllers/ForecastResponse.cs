using KickbaseAssistant.Infrastructure.Players;

namespace KickbaseAssistant.Api.Controllers;

public sealed record ForecastFactorResponse(string Key, string Label, double Points);

/// <summary>Prognose eines Spielers, wie Web-App und Android-App sie anzeigen.</summary>
/// <param name="ExpectedPoints">Mit allen Einsatzchancen verrechnet.</param>
/// <param name="PointsIfPlaying">Wenn er mindestens 60 Minuten spielt; <paramref name="Low"/> bis <paramref name="High"/> gilt für denselben Fall.</param>
/// <param name="StartProbability">Chance auf mindestens 60 Minuten.</param>
/// <param name="SubstituteProbability">Chance auf einen kürzeren Einsatz.</param>
/// <param name="Factors">Woraus sich <paramref name="PointsIfPlaying"/> zusammensetzt.</param>
/// <param name="Match">Das Spiel, für das sie gilt; null, wenn keins bekannt ist.</param>
public sealed record ForecastResponse(
    double ExpectedPoints,
    double PointsIfPlaying,
    int Low,
    int High,
    double StartProbability,
    double SubstituteProbability,
    double SubstitutePoints,
    IReadOnlyList<ForecastFactorResponse> Factors,
    ForecastMatch? Match)
{
    public static ForecastResponse From(PlayerForecast forecast)
    {
        var points = forecast.Points;
        return new ForecastResponse(
            Math.Round(points.Expected, 1),
            Math.Round(points.PointsIfLong, 1),
            points.Low,
            points.High,
            Math.Round(points.Chance.Long, 2),
            Math.Round(points.Chance.Short, 2),
            Math.Round(points.PointsIfShort, 1),
            [.. points.Factors.Select(factor => new ForecastFactorResponse(factor.Key, factor.Label, Math.Round(factor.Points, 1)))],
            forecast.Match);
    }
}
