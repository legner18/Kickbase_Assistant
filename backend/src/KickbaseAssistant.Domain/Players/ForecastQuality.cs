namespace KickbaseAssistant.Domain.Players;

/// <summary>Prognose und Ergebnis eines Spielers an einem Spieltag.</summary>
/// <param name="PointsIfLong">Erwartet bei mindestens 60 Minuten.</param>
/// <param name="LongChance">Vorhergesagte Chance darauf, 0-1.</param>
/// <param name="PlayedLong">Er hat mindestens 60 Minuten gespielt.</param>
/// <param name="SimpleAverage">Schnitt seiner letzten fünf Einsätze davor; null ohne Einsatz.</param>
public readonly record struct ForecastResult(
    int MatchdayNumber, double PointsIfLong, int Low, int High, double LongChance, int Points, bool PlayedLong, double? SimpleAverage)
{
    public bool InRange => Points >= Low && Points <= High;
}

/// <summary>Wie oft Spieler mit ähnlicher vorhergesagter Einsatzchance wirklich lange gespielt haben.</summary>
public sealed record ChanceCheck(double From, double To, int Players, double Predicted, double Actual);

/// <summary>
/// Wie gut die Prognose war. Punkte vergleicht sie nur bei Spielern mit mindestens 60 Minuten: Wer nicht
/// spielt, sagt etwas über die Einsatzchance aus, nicht über die Punkte - dafür gibt es <see cref="Chances"/>.
/// </summary>
/// <param name="Players">Spieler mit mindestens 60 Minuten.</param>
/// <param name="MeanError">Mittlere Abweichung in Punkten, egal in welche Richtung.</param>
/// <param name="Bias">Mittlere Abweichung mit Vorzeichen: positiv heißt, es wurden mehr Punkte als erwartet.</param>
/// <param name="InRange">Anteil innerhalb der Spanne; gemessen ist sie auf zwei Drittel.</param>
/// <param name="ComparedPlayers">Davon mit früheren Einsätzen; nur für sie gelten die nächsten beiden Werte.</param>
/// <param name="ComparedError">Mittlere Abweichung der Prognose bei diesen Spielern.</param>
/// <param name="SimpleError">Mittlere Abweichung, hätte man einfach den Schnitt der letzten fünf Einsätze genommen.</param>
public sealed record ForecastQuality(
    int Players,
    double? MeanError,
    double? Bias,
    double? InRange,
    int ComparedPlayers,
    double? ComparedError,
    double? SimpleError,
    IReadOnlyList<ChanceCheck> Chances)
{
    /// <summary>So viele Einsätze zählt der einfache Schnitt, wie die App früher rechnete.</summary>
    public const int SimpleAverageMatches = 5;

    private static readonly (double From, double To)[] ChanceSteps = [(0, 0.2), (0.2, 0.5), (0.5, 0.8), (0.8, 1)];

    public static ForecastQuality From(IReadOnlyCollection<ForecastResult> results)
    {
        var played = results.Where(result => result.PlayedLong).ToList();
        var compared = played.Where(result => result.SimpleAverage is not null).ToList();
        return new ForecastQuality(
            played.Count,
            Mean(played, result => Math.Abs(result.Points - result.PointsIfLong)),
            Mean(played, result => result.Points - result.PointsIfLong),
            Mean(played, result => result.InRange ? 1 : 0),
            compared.Count,
            Mean(compared, result => Math.Abs(result.Points - result.PointsIfLong)),
            Mean(compared, result => Math.Abs(result.Points - result.SimpleAverage!.Value)),
            [.. ChanceSteps.Select(step => Check(step.From, step.To, results)).OfType<ChanceCheck>()]);
    }

    private static ChanceCheck? Check(double from, double to, IEnumerable<ForecastResult> results)
    {
        var players = results.Where(result => result.LongChance >= from && (result.LongChance < to || to >= 1)).ToList();
        return players.Count == 0
            ? null
            : new ChanceCheck(
                from, to, players.Count, players.Average(result => result.LongChance), players.Average(result => result.PlayedLong ? 1.0 : 0));
    }

    private static double? Mean(IReadOnlyCollection<ForecastResult> results, Func<ForecastResult, double> value) =>
        results.Count == 0 ? null : results.Average(value);
}
