namespace KickbaseAssistant.Domain.Players;

/// <summary>Ein Punkt der Kickbase-Marktwerthistorie: Tag (Tage seit 1970) und Marktwert.</summary>
public readonly record struct MarketValueHistoryPoint(long DayIndex, double MarketValue);

/// <summary>Änderung über einen Zeitraum; null, wenn die Historie dafür nicht reicht.</summary>
public readonly record struct MarketValueChange(double Abs, double Percent);

public sealed record MarketValueChanges(
    MarketValueChange? Day,
    MarketValueChange? TwoWeeks,
    double MomentumScore);

/// <summary>
/// Marktwert-Änderungen aus der Kickbase-Historie, nach Kalendertagen statt nach Anzahl der Punkte:
/// „seit gestern“ ist der letzte Wert gegen den des Vortags, „14 Tage“ der letzte Wert gegen den
/// letzten Wert, der mindestens 14 Tage älter ist. Fehlt ein Tag in der Historie, gibt es für diesen
/// Zeitraum keine Angabe – lieber nichts als eine Zahl über einen falschen Zeitraum.
/// </summary>
public static class MarketValueChangeCalculator
{
    public const int MomentumWindowDays = 14;
    private const int MaxGapDays = 2;

    public static MarketValueChanges Compute(IReadOnlyList<MarketValueHistoryPoint> history)
    {
        var points = history.Where(p => p.MarketValue > 0).OrderBy(p => p.DayIndex).ToList();
        if (points.Count < 2)
        {
            return new MarketValueChanges(null, null, 50);
        }

        var last = points[^1];
        var previous = points[^2];
        var day = previous.DayIndex == last.DayIndex - 1 ? Change(previous, last) : (MarketValueChange?)null;

        // Startwert: letzter Wert am oder vor dem Fenster-Anfang, höchstens zwei Tage davor –
        // sonst würde eine lückenhafte Historie den Zeitraum unbemerkt auf Monate strecken.
        var windowStart = last.DayIndex - MomentumWindowDays;
        var start = points.LastOrDefault(p => p.DayIndex <= windowStart);
        var twoWeeks = start != default && start.DayIndex >= windowStart - MaxGapDays
            ? Change(start, last)
            : (MarketValueChange?)null;
        // ±10 % in 14 Tagen erreichen die Enden 0/100, 50 = unverändert.
        var score = twoWeeks is { } change ? Math.Clamp(50 + change.Percent * 5, 0, 100) : 50;
        return new MarketValueChanges(day, twoWeeks, score);
    }

    private static MarketValueChange Change(MarketValueHistoryPoint from, MarketValueHistoryPoint to)
    {
        var abs = to.MarketValue - from.MarketValue;
        return new MarketValueChange(abs, abs / from.MarketValue * 100);
    }
}
