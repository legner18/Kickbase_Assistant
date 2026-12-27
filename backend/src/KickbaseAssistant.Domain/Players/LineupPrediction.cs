namespace KickbaseAssistant.Domain.Players;

public enum LineupStatus
{
    Starting,
    Bench,
    Doubtful,
    Out,
}

public class LineupPrediction
{
    /// <summary>Quelle, wenn die Stufe aus der offiziellen Startelf stammt und keine Vorhersage mehr ist.</summary>
    public const string OfficialStartingElevenSource = "LigaInsider (Startelf)";

    public long Id { get; set; }
    public required string PlayerId { get; set; }
    public Player? Player { get; set; }
    public int MatchdayNumber { get; set; }

    /// <summary>Grober alter Status, aus <see cref="StartProbability"/> abgeleitet (siehe StartingChanceCalculator).</summary>
    public LineupStatus Status { get; set; }

    /// <summary>Startelf-Wahrscheinlichkeit in Kickbases fünf Stufen; null bei Zeilen vom alten Scraper.</summary>
    public StartingChance? StartProbability { get; set; }

    public required string Source { get; set; }
    public DateTimeOffset ScrapedAt { get; set; }
}

/// <summary>Verlauf der Aufstellungs-Prognosen für die Spielerseite.</summary>
public static class LineupHistory
{
    /// <summary>
    /// Fasst aufeinanderfolgende gleiche Einträge zusammen (Eingabe neueste zuerst). Von jeder Folge
    /// bleibt der älteste Eintrag, also der Zeitpunkt, seit dem der Stand gilt - der Scraper schreibt
    /// mehrmals täglich dieselbe Prognose. Höchstens <paramref name="max"/> Einträge, neueste zuerst.
    /// </summary>
    public static IReadOnlyList<T> CollapseRuns<T, TKey>(IEnumerable<T> newestFirst, Func<T, TKey> key, int max)
    {
        var result = new List<T>();
        var comparer = EqualityComparer<TKey>.Default;
        var currentKey = default(TKey);

        foreach (var entry in newestFirst)
        {
            var entryKey = key(entry);
            if (result.Count > 0 && comparer.Equals(entryKey, currentKey))
            {
                result[^1] = entry;
                continue;
            }

            if (result.Count == max)
            {
                break;
            }

            result.Add(entry);
            currentKey = entryKey;
        }

        return result;
    }
}
