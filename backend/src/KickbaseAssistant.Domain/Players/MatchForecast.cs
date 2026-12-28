namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Punkte-Prognose eines Spielers für ein Spiel, wie sie zuletzt vor dem Anpfiff stand. Damit lässt sich
/// hinterher vergleichen, wie gut sie war (<see cref="ForecastQuality"/>).
/// </summary>
public class MatchForecast
{
    public required string MatchId { get; set; }
    public LiveMatch? Match { get; set; }
    public required string PlayerId { get; set; }
    public Player? Player { get; set; }

    /// <summary>Sein Verein an diesem Tag; er kann danach gewechselt haben.</summary>
    public required string TeamId { get; set; }

    /// <summary>Erwartete Punkte einschließlich der Einsatzchancen.</summary>
    public double ExpectedPoints { get; set; }

    /// <summary>Erwartete Punkte, wenn er mindestens 60 Minuten spielt; dafür gilt auch die Spanne.</summary>
    public double PointsIfLong { get; set; }
    public int Low { get; set; }
    public int High { get; set; }

    /// <summary>Chance auf mindestens 60 Minuten, 0-1.</summary>
    public double LongChance { get; set; }

    /// <summary>Chance auf einen kürzeren Einsatz, 0-1.</summary>
    public double ShortChance { get; set; }

    public DateTimeOffset ForecastAt { get; set; }
}
