namespace KickbaseAssistant.Domain.Players;

/// <param name="ExpectedPoints">Punkte bei langem Einsatz, ohne die Chance darauf.</param>
public readonly record struct SellCandidate(
    string PlayerId, string PlayerName, int Position, int MarketValue, double ExpectedPoints, double StartProbability, bool Locked)
{
    /// <summary>Erwartete Punkte aus kürzeren Einsätzen, schon mit deren Chance verrechnet.</summary>
    public double SubstitutePoints { get; init; }

    public double WeightedPoints => ExpectedPoints * StartProbability + SubstitutePoints;

    public static SellCandidate From(Player player, PointsForecast forecast, bool locked) =>
        new(player.Id, player.Name, player.Position, player.MarketValue, forecast.PointsIfLong, forecast.Chance.Long, locked)
        {
            SubstitutePoints = forecast.ShortContribution,
        };
}

/// <param name="LostExpectedPoints">Was die beste Elf durch den Verkauf an erwarteten Punkten verliert.</param>
/// <param name="OpenSlots">Plätze der Elf, die danach leer bleiben; über 0 nur, wenn es nicht anders geht.</param>
public readonly record struct SellCombination(
    IReadOnlyList<string> PlayerIds, int Proceeds, double LostExpectedPoints, int RemainingSquadSize, double ResultingBalance, int OpenSlots);

/// <summary>
/// Umbauplan "Verkaufsplaner mit Kader-Constraints": sucht die Verkaufs-Kombination(en), die den
/// Kontostand über eine Zielschwelle bringen und dabei am wenigsten erwartete Punkte kosten, statt
/// "alle Verkaufskandidaten raus" wie im Kickbase Calculator. Reine Empfehlung - kein Sofortverkauf,
/// siehe Klassenkommentar.
///
/// Punkte bringt nur, wer aufgestellt ist. Ein Verkauf kostet deshalb, was die beste Elf danach
/// weniger erwarten lässt (erwartete Punkte über alle Standard-Formationen, wie
/// im <see cref="LineupOptimizer"/>) - der dritte Torwart kostet nichts, auch wenn er zuletzt gut war.
/// Bei gleichem Verlust gehen die Spieler mit der schwächeren Form.
///
/// Übrig bleiben muss die Mindestbesetzung (<see cref="RosterCheck"/>), und es zählen nur die
/// Kombinationen, nach denen die meisten Plätze der Elf besetzt sind: Eine Lücke gibt es nur, wenn
/// kein anderer Verkauf reicht - im Minus gäbe es zum Anpfiff gar keine Punkte. Spieler, ohne deren
/// Verkauf das Geld auch reicht, stehen in keiner Kombination.
///
/// Brute Force über alle Teilmengen der nicht gesperrten Spieler, wie vom Plan selbst für
/// 10-15 Spieler vorgeschlagen ("Knapsack-Variante ... reicht Brute Force"). Oberhalb von
/// <see cref="MaxBruteForceCandidates"/> wird nicht mehr vollständig durchsucht (2^n würde
/// explodieren) - für reguläre Kickbase-Kadergrößen (≤ 20) nie relevant.
///
/// Wichtig (explizite Plan-Vorgabe): Kaufpreis/Verlust-Gewinn fließen bewusst NICHT ein - das wäre
/// Sunk Cost. Nur aktueller Marktwert und erwartete Punkte zählen.
/// </summary>
public static class SellPlanOptimizer
{
    public const int MaxBruteForceCandidates = 20;

    private const int Positions = 4;

    /// <summary>Gewichtete Punkte eines Spielers und sein Bit in der Verkaufs-Maske (0 = unverkäuflich).</summary>
    private readonly record struct RankedPlayer(double WeightedPoints, int SaleBit);

    /// <summary>Beste Elf eines Kaders: besetzte Plätze und ihre erwarteten Punkte.</summary>
    private readonly record struct BestLineup(int FilledSlots, double Points);

    public static IReadOnlyList<SellCombination> FindBestCombinations(
        IReadOnlyList<SellCandidate> squad,
        double currentBalance,
        double targetBalance,
        int maxResults = 3)
    {
        var sellable = squad.Where(p => !p.Locked).ToList();
        if (sellable.Count > MaxBruteForceCandidates)
        {
            sellable = [.. sellable.OrderByDescending(p => p.MarketValue).Take(MaxBruteForceCandidates)];
        }

        var saleBits = sellable.Select((player, index) => (player.PlayerId, Bit: 1 << index)).ToDictionary(p => p.PlayerId, p => p.Bit);
        var ranked = Enumerable.Range(1, Positions)
            .Select(position => squad
                .Where(p => p.Position == position)
                .OrderByDescending(p => p.WeightedPoints)
                .Select(p => new RankedPlayer(p.WeightedPoints, saleBits.GetValueOrDefault(p.PlayerId)))
                .ToArray())
            .ToArray();

        var results = new List<(int Mask, int Proceeds, BestLineup Lineup)>();
        for (var mask = 0; mask < (1 << sellable.Count); mask++)
        {
            var proceeds = 0;
            var cheapest = int.MaxValue;
            for (var i = 0; i < sellable.Count; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    proceeds += sellable[i].MarketValue;
                    cheapest = Math.Min(cheapest, sellable[i].MarketValue);
                }
            }

            var resultingBalance = currentBalance + proceeds;
            var oneSaleTooMany = mask != 0 && resultingBalance - cheapest >= targetBalance;
            if (resultingBalance >= targetBalance && !oneSaleTooMany && FindBestLineup(ranked, mask) is { } lineup)
            {
                results.Add((mask, proceeds, lineup));
            }
        }

        if (results.Count == 0)
        {
            return [];
        }

        var before = FindBestLineup(ranked, soldMask: 0)!.Value;
        var mostFilledSlots = results.Max(r => r.Lineup.FilledSlots);
        return results
            .Where(r => r.Lineup.FilledSlots == mostFilledSlots)
            .Select(r =>
            {
                var sold = sellable.Where((_, index) => (r.Mask & (1 << index)) != 0).ToList();
                return (
                    SoldPoints: sold.Sum(p => p.ExpectedPoints),
                    Combination: new SellCombination(
                        [.. sold.Select(p => p.PlayerId)],
                        r.Proceeds,
                        // Gerundet, damit Rechenreste gleich gute Verkäufe nicht trennen.
                        Math.Max(0, Math.Round(before.Points - r.Lineup.Points, 6)),
                        squad.Count - sold.Count,
                        currentBalance + r.Proceeds,
                        Formation.OutfieldPlayers + 1 - r.Lineup.FilledSlots));
            })
            .OrderBy(r => r.Combination.LostExpectedPoints)
            .ThenBy(r => r.SoldPoints)
            .ThenByDescending(r => r.Combination.RemainingSquadSize)
            .Take(maxResults)
            .Select(r => r.Combination)
            .ToList();
    }

    /// <summary>
    /// Beste Elf ohne die verkauften Spieler. Fehlen Spieler für jede Formation, zählt die mit den
    /// meisten besetzten Plätzen; null, wenn die Mindestbesetzung nicht mehr steht.
    /// </summary>
    private static BestLineup? FindBestLineup(RankedPlayer[][] ranked, int soldMask)
    {
        // pointsOfBest[(p * width) + n] = Punkte der n besten übrigen Spieler auf Position p + 1.
        const int width = Formation.OutfieldPlayers + 1;
        Span<double> pointsOfBest = stackalloc double[Positions * width];
        Span<int> available = stackalloc int[Positions];
        for (var position = 0; position < Positions; position++)
        {
            var count = 0;
            foreach (var player in ranked[position])
            {
                if ((player.SaleBit & soldMask) == 0 && count < Formation.OutfieldPlayers)
                {
                    pointsOfBest[(position * width) + count + 1] = pointsOfBest[(position * width) + count] + player.WeightedPoints;
                    count++;
                }
            }

            available[position] = count;
        }

        foreach (var (position, minCount, _) in RosterCheck.Requirements)
        {
            if (available[position - 1] < minCount)
            {
                return null;
            }
        }

        var best = new BestLineup(0, 0);
        foreach (var formation in LineupOptimizer.StandardFormations)
        {
            var defenders = Math.Min(formation.Defenders, available[1]);
            var midfielders = Math.Min(formation.Midfielders, available[2]);
            var forwards = Math.Min(formation.Forwards, available[3]);
            var filled = 1 + defenders + midfielders + forwards;
            var points = pointsOfBest[1] + pointsOfBest[width + defenders] + pointsOfBest[(2 * width) + midfielders]
                + pointsOfBest[(3 * width) + forwards];
            if (filled > best.FilledSlots || (filled == best.FilledSlots && points > best.Points))
            {
                best = new BestLineup(filled, points);
            }
        }

        return best;
    }
}
