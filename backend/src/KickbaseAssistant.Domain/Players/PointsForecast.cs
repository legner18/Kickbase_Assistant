namespace KickbaseAssistant.Domain.Players;

/// <summary>Ein Einsatz der laufenden Saison.</summary>
/// <param name="PlayedLong">Mindestens 60 Minuten - so steht es als StartedInLineup in der Datenbank.</param>
/// <param name="LuckyGoals">Tore über dem, was seine Abschlüsse erwarten ließen (siehe ChanceQuality); 0, wenn unbekannt.</param>
/// <param name="PenaltyPoints">Punkte aus verwandelten und verschossenen Elfmetern.</param>
public readonly record struct SeasonMatch(int MatchdayNumber, int Points, bool PlayedLong, double LuckyGoals = 0, int PenaltyPoints = 0);

/// <summary>Einsatzchancen: lang = mindestens 60 Minuten, kurz = eingewechselt oder früh ausgewechselt.</summary>
public readonly record struct PlayingChance(double Long, double Short);

/// <summary>Aussicht auf das Spiel, aus Sicht des Vereins.</summary>
/// <param name="WinDifference">Siegchance minus Niederlagenchance, -1 bis 1.</param>
/// <param name="HomeShare">Teil davon, der am Heimvorteil liegt (auswärts negativ).</param>
public readonly record struct MatchOutlook(double WinDifference, double HomeShare);

public enum SetPieceRole
{
    None,
    Candidate,
    Main,
}

/// <summary>Was die Prognose über Spieler und Spiel weiß. Alles außer der Position darf fehlen.</summary>
public sealed record PointsForecastInput
{
    public required int Position { get; init; }

    /// <summary>Spieltag, für den gerechnet wird; ältere Einsätze zählen etwas weniger.</summary>
    public int MatchdayNumber { get; init; }

    public IReadOnlyList<SeasonMatch> Season { get; init; } = [];

    /// <summary>Lange Einsätze der Vorsaison in derselben Liga und ihre Punkte zusammen.</summary>
    public int PreviousSeasonMatches { get; init; }
    public int PreviousSeasonPoints { get; init; }

    public PlayingChance Chance { get; init; }
    public MatchOutlook? Match { get; init; }

    /// <summary>Anteil an den Elfmetern seines Vereins, wenn er spielt (0-1).</summary>
    public double PenaltyShare { get; init; }
    public SetPieceRole Corners { get; init; }
    public SetPieceRole FreeKicks { get; init; }

    /// <summary>Pokal- oder Europapokalspiel in den Tagen davor.</summary>
    public bool PlayedMidweek { get; init; }
}

/// <summary>Ein Grund mit seinem Beitrag in Punkten; der erste ist immer die Form.</summary>
public sealed record ForecastFactor(string Key, string Label, double Points);

/// <param name="Expected">Erwartete Punkte einschließlich der Einsatzchancen.</param>
/// <param name="PointsIfLong">Erwartete Punkte, wenn er mindestens 60 Minuten spielt.</param>
/// <param name="PointsIfShort">Erwartete Punkte bei einem kürzeren Einsatz.</param>
/// <param name="Low">Untere Grenze: In zwei von drei Fällen liegen die Punkte eines langen Einsatzes dazwischen.</param>
/// <param name="High">Obere Grenze, siehe <paramref name="Low"/>.</param>
public sealed record PointsForecast(
    double Expected,
    double PointsIfLong,
    double PointsIfShort,
    PlayingChance Chance,
    int Low,
    int High,
    IReadOnlyList<ForecastFactor> Factors)
{
    /// <summary>Beitrag der kurzen Einsätze zu <see cref="Expected"/>.</summary>
    public double ShortContribution => Chance.Short * PointsIfShort;
}

/// <summary>
/// Erwartete Punkte am nächsten Spieltag. Die eine Rechnung für Aufstellung, Dreamteam,
/// Verkaufsplaner, Kontostand-Wächter, Live-Hochrechnung und Spielerseite.
///
/// Erwartung = Chance auf mindestens 60 Minuten × Punkte bei langem Einsatz
///           + Chance auf einen kürzeren Einsatz × Punkte bei kurzem Einsatz.
///
/// Punkte bei langem Einsatz = Form + Spielaussicht + Torchancen + Elfmeter + Standards - Belastung.
/// Die Form ist der Schnitt der langen Einsätze, zur Mitte gezogen: Wenige Spiele sagen wenig, deshalb
/// zählen Vorsaison und Positionsschnitt wie <see cref="PriorMatches"/> weitere Einsätze mit.
///
/// Alle Zahlen stammen aus einer Messung am 27.12.2026: Form eingestellt an den Saisons 2023/24 bis
/// 2025/26, geprüft an den Spieltagen 4-14 der Saison 2026/27. Der mittlere Fehler je Spieler sank
/// gegenüber "Schnitt der letzten fünf Einsätze" von 57 auf 49 Punkte. Neuere Spiele stark zu
/// gewichten machte es nicht besser, deshalb zählt jeder Spieltag nur 3 % weniger als der folgende.
/// </summary>
public static class PointsForecastCalculator
{
    /// <summary>Gewicht je Spieltag, den ein Einsatz zurückliegt.</summary>
    public const double RecencyWeight = 0.97;

    /// <summary>So viele Einsätze zählt die Erwartung vor der Saison mit.</summary>
    public const double PriorMatches = 9;

    /// <summary>So viele durchschnittliche Einsätze kommen zur Vorsaison dazu.</summary>
    private const double PreviousSeasonPriorMatches = 6;

    /// <summary>Wer in der Vorsaison nicht lange gespielt hat, liegt im Schnitt etwas unter seiner Position.</summary>
    private const double NewcomerDiscount = 8;

    /// <summary>Punkte zwischen sicherer Niederlage und offenem Spiel bzw. offenem Spiel und sicherem Sieg.</summary>
    private const double WinDifferencePoints = 55;

    /// <summary>So viel bleibt von einem Tor, das die Abschlüsse nicht hergaben, künftig aus.</summary>
    private const double LuckyGoalPoints = 40;

    /// <summary>Elfmeter je Verein und Spiel (0,15) × Punkte je Elfmeter (77 % × 80 - 23 % × 60).</summary>
    private const double PenaltyPointsPerMatch = 7.3;

    private const double MainCornerPoints = 5;
    private const double CandidateCornerPoints = 1.5;
    private const double MainFreeKickPoints = 3;
    private const double MidweekPoints = -2;

    private const double ShortAppearancePoints = 30;
    private const double ShortPriorMatches = 10;

    /// <summary>Beiträge unter dieser Grenze werden nicht als Grund genannt (gerechnet werden sie).</summary>
    private const double SmallestShownFactor = 0.5;

    public static PointsForecast Forecast(PointsForecastInput input)
    {
        var form = 0.0;
        var luckyGoals = 0.0;
        var penaltyPoints = 0.0;
        var weights = PriorMatches;
        foreach (var match in input.Season.Where(match => match.PlayedLong))
        {
            var weight = Math.Pow(RecencyWeight, Math.Max(0, input.MatchdayNumber - 1 - match.MatchdayNumber));
            form += weight * match.Points;
            luckyGoals += weight * match.LuckyGoals;
            penaltyPoints += weight * match.PenaltyPoints;
            weights += weight;
        }

        form = (form + PriorMatches * ExpectationBeforeSeason(input)) / weights;

        var home = (input.Match?.HomeShare ?? 0) * WinDifferencePoints;
        var opponent = (input.Match?.WinDifference ?? 0) * WinDifferencePoints - home;
        var setPieces = CornerPoints(input.Corners) + (input.FreeKicks == SetPieceRole.Main ? MainFreeKickPoints : 0);
        ForecastFactor[] factors =
        [
            new("form", "Form", form),
            new("opponent", "Gegner", opponent),
            new("home", home >= 0 ? "Heimspiel" : "Auswärtsspiel", home),
            new("chances", "Torchancen", -LuckyGoalPoints * luckyGoals / weights),
            // Was er mit Elfmetern geholt hat, steckt in der Form und wird durch die Erwartung ersetzt.
            new("penalties", "Elfmeter", PenaltyPointsPerMatch * Math.Clamp(input.PenaltyShare, 0, 1) - penaltyPoints / weights),
            new("setPieces", "Ecken und Freistöße", setPieces),
            new("midweek", "Englische Woche", input.PlayedMidweek ? MidweekPoints : 0),
        ];

        var pointsIfLong = Math.Max(0, factors.Sum(factor => factor.Points));
        var pointsIfShort = ShortPoints(input.Season);
        var (low, high) = Range(input.Position, pointsIfLong);
        return new PointsForecast(
            input.Chance.Long * pointsIfLong + input.Chance.Short * pointsIfShort,
            pointsIfLong,
            pointsIfShort,
            input.Chance,
            low,
            high,
            [.. factors.Where(factor => factor.Key == "form" || Math.Abs(factor.Points) >= SmallestShownFactor)]);
    }

    /// <summary>Vorsaison, mit dem Schnitt der Position aufgefüllt.</summary>
    private static double ExpectationBeforeSeason(PointsForecastInput input)
    {
        var average = PositionAverage(input.Position);
        return input.PreviousSeasonMatches > 0
            ? (input.PreviousSeasonPoints + PreviousSeasonPriorMatches * average) / (input.PreviousSeasonMatches + PreviousSeasonPriorMatches)
            : average - NewcomerDiscount;
    }

    /// <summary>Schnitt langer Einsätze je Position über drei Saisons.</summary>
    private static double PositionAverage(int position) => position switch
    {
        1 => 94,
        2 => 95,
        _ => 97,
    };

    private static double CornerPoints(SetPieceRole role) => role switch
    {
        SetPieceRole.Main => MainCornerPoints,
        SetPieceRole.Candidate => CandidateCornerPoints,
        _ => 0,
    };

    private static double ShortPoints(IReadOnlyList<SeasonMatch> season)
    {
        var points = season.Where(match => !match.PlayedLong).Select(match => (double)match.Points).ToList();
        return (points.Sum() + ShortPriorMatches * ShortAppearancePoints) / (points.Count + ShortPriorMatches);
    }

    /// <summary>Gemessene Streuung je Position, etwas breiter bei hoher Erwartung. Stürmer streuen am meisten.</summary>
    private static (int Low, int High) Range(int position, double points)
    {
        var (below, above) = position switch
        {
            1 => (52.0, 57.0),
            2 => (53.0, 50.0),
            4 => (76.0, 70.0),
            _ => (61.0, 57.0),
        };
        var width = Math.Clamp(Math.Sqrt(points / 97), 0.85, 1.25);
        return ((int)Math.Round(points - below * width), (int)Math.Round(points + above * width));
    }
}
