namespace KickbaseAssistant.Domain.Leagues;

/// <summary>Marktwert eines Spielers an einem Tag.</summary>
public readonly record struct MarketValuePoint(DateOnly Date, int MarketValue);

/// <summary>Ein Kauf oder Verkauf, auf den Kalendertag genau.</summary>
public readonly record struct SquadChange(string PlayerId, TransferType Type, DateOnly Date);

/// <summary>Teamwert an einem Tag; <see cref="MissingPlayers"/> zählt Spieler ohne bekannten Marktwert.</summary>
public readonly record struct TeamValuePoint(DateOnly Date, long TeamValue, int PlayerCount, int MissingPlayers);

/// <summary>
/// Teamwert-Verlauf eines Managers. Kickbase liefert keinen Verlauf des Teamwerts, nur den
/// Marktwert-Verlauf je Spieler - der Kader eines vergangenen Tages wird deshalb aus dem heutigen
/// Kader und den Transfers zurückgerechnet: Käufe nach dem Tag fallen weg, Verkäufe nach dem Tag
/// kommen wieder dazu. Ein Transfer am Tag selbst zählt schon (Kickbase setzt die Marktwerte erst
/// abends um 22 Uhr).
/// </summary>
public static class TeamValueHistoryCalculator
{
    public static IReadOnlyList<TeamValuePoint> Calculate(
        IEnumerable<string> currentSquad,
        IEnumerable<SquadChange> changes,
        IReadOnlyDictionary<string, IReadOnlyList<MarketValuePoint>> histories,
        DateOnly from,
        DateOnly to)
    {
        var squad = new HashSet<string>(currentSquad);
        var pending = changes.Where(c => c.Date > from).OrderByDescending(c => c.Date).ToList();
        var next = 0;
        var result = new List<TeamValuePoint>();

        for (var day = to; day >= from; day = day.AddDays(-1))
        {
            // Alle Transfers nach diesem Tag rückgängig machen, neueste zuerst.
            while (next < pending.Count && pending[next].Date > day)
            {
                var change = pending[next++];
                if (change.Type == TransferType.Buy)
                {
                    squad.Remove(change.PlayerId);
                }
                else
                {
                    squad.Add(change.PlayerId);
                }
            }

            long value = 0;
            var missing = 0;
            foreach (var playerId in squad)
            {
                var marketValue = histories.TryGetValue(playerId, out var history) ? ValueOn(history, day) : null;
                if (marketValue is null)
                {
                    missing++;
                }
                else
                {
                    value += marketValue.Value;
                }
            }

            // Tage, an denen für keinen Spieler ein Marktwert bekannt ist, ergeben keinen Punkt.
            if (squad.Count > missing)
            {
                result.Add(new TeamValuePoint(day, value, squad.Count, missing));
            }
        }

        result.Reverse();
        return result;
    }

    /// <summary>Letzter bekannter Wert an oder vor dem Tag; die Liste ist nach Datum sortiert.</summary>
    private static int? ValueOn(IReadOnlyList<MarketValuePoint> history, DateOnly day)
    {
        int? value = null;
        foreach (var point in history)
        {
            if (point.Date > day)
            {
                break;
            }

            value = point.MarketValue;
        }

        return value;
    }
}
