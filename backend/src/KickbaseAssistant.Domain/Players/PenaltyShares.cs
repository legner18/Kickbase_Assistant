namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Wer die Elfmeter eines Vereins wahrscheinlich schießt. Die Liste der Schützen stammt vom
/// Saisonbeginn; wer in dieser Saison wirklich angetreten ist, zählt deshalb je Elfmeter doppelt so
/// viel wie ein genannter Hauptschütze.
/// </summary>
public static class PenaltyShares
{
    private const double MainTakerWeight = 1;
    private const double CandidateWeight = 0.25;
    private const double TakenWeight = 2;

    /// <summary>Anteil je Spieler; zusammen 1. Leer, wenn niemand bekannt ist.</summary>
    /// <param name="listed">Genannte Schützen, die spielen können.</param>
    /// <param name="taken">In dieser Saison geschossene Elfmeter je Spieler, der spielen kann.</param>
    public static IReadOnlyDictionary<string, double> ForTeam(
        IEnumerable<(string PlayerId, bool IsMain)> listed, IEnumerable<(string PlayerId, int Count)> taken)
    {
        var weights = listed.Select(taker => (taker.PlayerId, Weight: taker.IsMain ? MainTakerWeight : CandidateWeight))
            .Concat(taken.Select(taker => (taker.PlayerId, Weight: TakenWeight * taker.Count)))
            .GroupBy(taker => taker.PlayerId)
            .ToDictionary(taker => taker.Key, taker => taker.Sum(entry => entry.Weight));
        var total = weights.Values.Sum();
        return weights.ToDictionary(taker => taker.Key, taker => taker.Value / total);
    }
}
