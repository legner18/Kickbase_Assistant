namespace KickbaseAssistant.Domain.Leagues;

/// <summary>Ein gespeicherter Liga-Transfer ist eindeutig über Spieler, Richtung und Zeitpunkt (wie der Index der Tabelle).</summary>
public readonly record struct TransferKey(string PlayerId, TransferType Type, DateTimeOffset OccurredAt);

/// <summary>
/// Neue Transfers eines Managers zwischen zwei Liga-Analysen nachtragen (siehe LeagueAnalysisJob):
/// welche aus Kickbases Transferverlauf noch fehlen und wie sie den geschätzten Kontostand ändern.
/// </summary>
public static class TransferHistorySync
{
    /// <summary>Transfers, die noch nicht gespeichert sind; doppelte im Verlauf zählen einmal.</summary>
    public static IReadOnlyList<T> FindNew<T>(IEnumerable<T> fetched, Func<T, TransferKey> key, IEnumerable<TransferKey> stored)
    {
        var known = stored.ToHashSet();
        return fetched.Where(transfer => known.Add(key(transfer))).ToList();
    }

    /// <summary>
    /// Käufe senken den geschätzten Kontostand, Verkäufe erhöhen ihn - dieselbe Rechnung wie
    /// Startbudget minus Nettoausgaben in der Liga-Analyse, nur für die neuen Transfers.
    /// </summary>
    public static double BudgetChange(IEnumerable<(TransferType Type, int Price)> transfers) =>
        transfers.Sum(transfer => transfer.Type == TransferType.Buy ? -(double)transfer.Price : transfer.Price);
}
