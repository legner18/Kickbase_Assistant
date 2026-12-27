namespace KickbaseAssistant.Domain.Players;

public readonly record struct DreamTeamCandidate(string PlayerId, int Position, long MarketValue, double ExpectedPoints);

public sealed record DreamTeamResult(
    Formation Formation, IReadOnlyList<DreamTeamCandidate> Players, long TotalMarketValue, double TotalExpectedPoints);

/// <param name="SlotPlayerIds">Spieler-Id je Platz wie bei <see cref="DreamTeamPlanValidator.SlotPositions"/>, null = leer.</param>
public sealed record SquadLineup(Formation Formation, IReadOnlyList<string?> SlotPlayerIds);

/// <summary>
/// Phase 5 "Dreamteam": die Elf mit den meisten erwarteten Punkten aus allen Bundesliga-Spielern,
/// deren Marktwerte zusammen ein Budget nicht überschreiten. Reines Planungswerkzeug - nichts davon
/// geht an Kickbase.
///
/// Ohne Budget (oder wenn die besten Spieler je Position ohnehin hineinpassen) ist das einfach die
/// Spitze jeder Position. Mit Budget ist es ein Rucksackproblem mit fester Anzahl je Position:
/// <list type="number">
/// <item>Je Position fallen Spieler weg, die von mindestens so vielen anderen dominiert werden
/// (mehr Punkte bei höchstens gleichem Preis), wie die Formation dort Plätze hat - die kommen in
/// keiner besten Elf vor.</item>
/// <item>Je Position eine dynamische Programmierung "genau k Spieler mit höchstens c Budget-Einheiten",
/// die vier Tabellen werden danach zusammengeführt. Eine Einheit ist mindestens 0,1 Mio., bei großen
/// Budgets gröber (höchstens <see cref="MaxBudgetUnits"/> Einheiten). Preise werden auf ganze
/// Einheiten aufgerundet - die Elf passt so immer ins echte Budget.</item>
/// <item>Weil das Aufrunden ein paar Euro verschenken kann, prüfen danach Einzeltausche mit den
/// genauen Preisen, ob sich noch Punkte holen lassen.</item>
/// </list>
/// Bei ~500 Spielern dauert das wenige Millisekunden.
/// </summary>
public static class DreamTeamOptimizer
{
    private const long MinBudgetUnit = 100_000;
    private const int MaxBudgetUnits = 2_000;
    private const int MaxImprovementRounds = 200;
    private const double Epsilon = 1e-9;
    private const int RecentMatchdayCount = 5;

    /// <summary>"4-4-2" → Formation, nur die Standard-Formationen von Kickbase.</summary>
    public static bool TryParseFormation(string? text, out Formation formation)
    {
        if (LineupValidator.ParseFormation(text) is { } standard)
        {
            formation = standard;
            return true;
        }

        formation = default;
        return false;
    }

    /// <summary>Plätze je Position (1 TW, 2 ABW, 3 MF, 4 ST) für eine Formation.</summary>
    public static IReadOnlyList<(int Position, int Count)> Requirements(Formation formation) =>
        [(1, 1), (2, formation.Defenders), (3, formation.Midfielders), (4, formation.Forwards)];

    /// <summary>
    /// Wie PlayerMetricsService.ComputeExpectedPointsAsync: Ø Punkte der letzten (bis zu) 5
    /// gespielten Spieltage der laufenden Saison, sonst der Saison-Durchschnitt.
    /// </summary>
    public static double FormPoints(
        IEnumerable<(int MatchdayNumber, int Points, int MinutesPlayed)> currentSeasonMatchdays, double fallbackAveragePoints)
    {
        var recent = currentSeasonMatchdays
            .Where(matchday => matchday.MinutesPlayed > 0)
            .OrderByDescending(matchday => matchday.MatchdayNumber)
            .Take(RecentMatchdayCount)
            .Select(matchday => (double)matchday.Points)
            .ToList();

        return recent.Count > 0 ? recent.Average() : fallbackAveragePoints;
    }

    /// <summary>
    /// Beste Elf für die Formation. <paramref name="budget"/> null heißt "ohne Grenze". Liefert null,
    /// wenn eine Position zu wenige Spieler hat oder keine Elf ins Budget passt.
    /// </summary>
    public static DreamTeamResult? FindBest(IReadOnlyList<DreamTeamCandidate> candidates, Formation formation, long? budget)
    {
        var requirements = Requirements(formation);
        var groups = candidates
            .Where(candidate => candidate.MarketValue >= 0)
            .DistinctBy(candidate => candidate.PlayerId)
            .GroupBy(candidate => candidate.Position)
            .ToDictionary(group => group.Key, group => group.OrderBy(candidate => candidate, BestFirst).ToList());

        foreach (var (position, count) in requirements)
        {
            if (!groups.TryGetValue(position, out var group) || group.Count < count)
            {
                return null;
            }
        }

        var unconstrained = requirements.SelectMany(r => groups[r.Position].Take(r.Count)).ToList();
        if (budget is not { } limit || unconstrained.Sum(c => c.MarketValue) <= limit)
        {
            return Build(formation, unconstrained);
        }

        var cheapest = requirements
            .SelectMany(r => groups[r.Position].OrderBy(c => c.MarketValue).ThenBy(c => c, BestFirst).Take(r.Count))
            .ToList();
        if (cheapest.Sum(c => c.MarketValue) > limit)
        {
            return null;
        }

        var start = SolveKnapsack(requirements, groups, limit) ?? cheapest;
        return Build(formation, Improve(start, groups, limit));
    }

    /// <summary>
    /// Beste Elf aus einem Kader über alle Standard-Formationen, ohne Budget. Gibt der Kader keine
    /// volle Elf her, bleiben so wenige Plätze wie möglich leer.
    /// </summary>
    public static SquadLineup FindBestFromSquad(IReadOnlyList<DreamTeamCandidate> squad)
    {
        var groups = squad.ToLookup(player => player.Position);
        return LineupOptimizer.StandardFormations
            .Select(formation => (
                Formation: formation,
                Slots: Requirements(formation)
                    .SelectMany(r =>
                    {
                        var best = groups[r.Position].OrderBy(player => player, BestFirst).Take(r.Count).ToList();
                        return best.Select(player => (DreamTeamCandidate?)player)
                            .Concat(Enumerable.Repeat<DreamTeamCandidate?>(null, r.Count - best.Count));
                    })
                    .ToList()))
            .OrderByDescending(lineup => lineup.Slots.Count(player => player is not null))
            .ThenByDescending(lineup => lineup.Slots.Sum(player => player?.ExpectedPoints ?? 0))
            .Select(lineup => new SquadLineup(lineup.Formation, [.. lineup.Slots.Select(player => player?.PlayerId)]))
            .First();
    }

    /// <summary>Mehr Punkte zuerst, bei Gleichstand der günstigere, dann stabil nach Id.</summary>
    private static readonly Comparer<DreamTeamCandidate> BestFirst = Comparer<DreamTeamCandidate>.Create((a, b) =>
    {
        var byPoints = b.ExpectedPoints.CompareTo(a.ExpectedPoints);
        if (byPoints != 0)
        {
            return byPoints;
        }

        var byValue = a.MarketValue.CompareTo(b.MarketValue);
        return byValue != 0 ? byValue : string.CompareOrdinal(a.PlayerId, b.PlayerId);
    });

    private static DreamTeamResult Build(Formation formation, IReadOnlyList<DreamTeamCandidate> players)
    {
        var ordered = players.OrderBy(c => c.Position).ThenBy(c => c, BestFirst).ToList();
        return new DreamTeamResult(formation, ordered, ordered.Sum(c => c.MarketValue), ordered.Sum(c => c.ExpectedPoints));
    }

    /// <summary>
    /// Spieler, die von mindestens <paramref name="slots"/> anderen dominiert werden, fallen weg:
    /// In einer Elf mit ihm ist mindestens einer der Dominierenden frei, der Tausch kostet nichts
    /// und bringt keine Punkte weniger. <paramref name="sortedBestFirst"/> ist nach BestFirst sortiert,
    /// jeder Vorgänger hat also mindestens so viele Punkte.
    /// </summary>
    private static List<DreamTeamCandidate> Prune(List<DreamTeamCandidate> sortedBestFirst, int slots)
    {
        var kept = new List<DreamTeamCandidate>();
        for (var i = 0; i < sortedBestFirst.Count; i++)
        {
            var dominators = 0;
            for (var j = 0; j < i && dominators < slots; j++)
            {
                if (sortedBestFirst[j].MarketValue <= sortedBestFirst[i].MarketValue)
                {
                    dominators++;
                }
            }

            if (dominators < slots)
            {
                kept.Add(sortedBestFirst[i]);
            }
        }

        return kept;
    }

    private sealed record PositionTable(
        List<DreamTeamCandidate> Players, int[] Weights, int Count, double[] Best, bool[,,] Taken);

    private static List<DreamTeamCandidate>? SolveKnapsack(
        IReadOnlyList<(int Position, int Count)> requirements,
        Dictionary<int, List<DreamTeamCandidate>> groups,
        long budget)
    {
        var unit = Math.Max(MinBudgetUnit, (budget + MaxBudgetUnits - 1) / MaxBudgetUnits);
        var capacity = (int)(budget / unit);

        var tables = requirements
            .Select(r => BuildPositionTable(Prune(groups[r.Position], r.Count), r.Count, capacity, unit))
            .ToList();

        // Tabellen nacheinander zusammenführen; splits[i][c] = Einheiten für die Positionen 0..i-1.
        var combined = tables[0].Best;
        var splits = new List<int[]>();
        for (var i = 1; i < tables.Count; i++)
        {
            var next = tables[i].Best;
            var merged = new double[capacity + 1];
            var split = new int[capacity + 1];
            for (var c = 0; c <= capacity; c++)
            {
                var best = double.NegativeInfinity;
                var bestSplit = -1;
                for (var a = 0; a <= c; a++)
                {
                    if (double.IsNegativeInfinity(combined[a]) || double.IsNegativeInfinity(next[c - a]))
                    {
                        continue;
                    }

                    var value = combined[a] + next[c - a];
                    if (value > best + Epsilon)
                    {
                        best = value;
                        bestSplit = a;
                    }
                }

                merged[c] = best;
                split[c] = bestSplit;
            }

            combined = merged;
            splits.Add(split);
        }

        if (double.IsNegativeInfinity(combined[capacity]))
        {
            return null;
        }

        var allotted = new int[tables.Count];
        var remaining = capacity;
        for (var i = tables.Count - 1; i >= 1; i--)
        {
            var forPrevious = splits[i - 1][remaining];
            allotted[i] = remaining - forPrevious;
            remaining = forPrevious;
        }

        allotted[0] = remaining;

        var selected = new List<DreamTeamCandidate>();
        for (var i = 0; i < tables.Count; i++)
        {
            selected.AddRange(Reconstruct(tables[i], allotted[i]));
        }

        return selected;
    }

    /// <summary>best[c] = meiste Punkte mit genau <paramref name="count"/> Spielern für höchstens c Einheiten.</summary>
    private static PositionTable BuildPositionTable(List<DreamTeamCandidate> players, int count, int capacity, long unit)
    {
        var weights = players.Select(p => (int)Math.Min(capacity + 1L, (p.MarketValue + unit - 1) / unit)).ToArray();
        var dp = new double[count + 1, capacity + 1];
        for (var j = 1; j <= count; j++)
        {
            for (var c = 0; c <= capacity; c++)
            {
                dp[j, c] = double.NegativeInfinity;
            }
        }

        var taken = new bool[players.Count, count + 1, capacity + 1];
        for (var i = 0; i < players.Count; i++)
        {
            var weight = weights[i];
            if (weight > capacity)
            {
                continue;
            }

            var points = players[i].ExpectedPoints;
            for (var j = count; j >= 1; j--)
            {
                for (var c = capacity; c >= weight; c--)
                {
                    var previous = dp[j - 1, c - weight];
                    if (double.IsNegativeInfinity(previous))
                    {
                        continue;
                    }

                    if (previous + points > dp[j, c] + Epsilon)
                    {
                        dp[j, c] = previous + points;
                        taken[i, j, c] = true;
                    }
                }
            }
        }

        var best = new double[capacity + 1];
        for (var c = 0; c <= capacity; c++)
        {
            best[c] = dp[count, c];
        }

        return new PositionTable(players, weights, count, best, taken);
    }

    private static IEnumerable<DreamTeamCandidate> Reconstruct(PositionTable table, int capacity)
    {
        var j = table.Count;
        var c = capacity;
        for (var i = table.Players.Count - 1; i >= 0 && j > 0; i--)
        {
            if (table.Taken[i, j, c])
            {
                yield return table.Players[i];
                c -= table.Weights[i];
                j--;
            }
        }
    }

    /// <summary>
    /// Einzeltausche innerhalb einer Position mit den genauen Preisen: nimmt jeweils den Tausch
    /// mit dem größten Punktgewinn (bei gleichen Punkten den mit der größten Ersparnis), solange
    /// das Budget hält.
    /// </summary>
    private static List<DreamTeamCandidate> Improve(
        List<DreamTeamCandidate> start, Dictionary<int, List<DreamTeamCandidate>> groups, long budget)
    {
        var selected = start.ToList();
        var selectedIds = selected.Select(c => c.PlayerId).ToHashSet();
        var total = selected.Sum(c => c.MarketValue);

        for (var round = 0; round < MaxImprovementRounds; round++)
        {
            var bestGain = 0.0;
            var bestSaving = 0L;
            var bestOut = -1;
            DreamTeamCandidate bestIn = default;

            for (var s = 0; s < selected.Count; s++)
            {
                var current = selected[s];
                foreach (var replacement in groups[current.Position])
                {
                    if (selectedIds.Contains(replacement.PlayerId)
                        || total - current.MarketValue + replacement.MarketValue > budget)
                    {
                        continue;
                    }

                    var gain = replacement.ExpectedPoints - current.ExpectedPoints;
                    var saving = current.MarketValue - replacement.MarketValue;
                    var better = gain > bestGain + Epsilon
                        || (gain >= bestGain - Epsilon && gain > -Epsilon && saving > bestSaving);
                    if (better && (gain > Epsilon || saving > 0))
                    {
                        bestGain = gain;
                        bestSaving = saving;
                        bestOut = s;
                        bestIn = replacement;
                    }
                }
            }

            if (bestOut < 0)
            {
                break;
            }

            selectedIds.Remove(selected[bestOut].PlayerId);
            total += bestIn.MarketValue - selected[bestOut].MarketValue;
            selected[bestOut] = bestIn;
            selectedIds.Add(bestIn.PlayerId);
        }

        return selected;
    }
}
