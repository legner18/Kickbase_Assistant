namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Prüft einen Dreamteam-Plan vor dem Speichern und bringt einen gespeicherten Plan beim Laden auf
/// den aktuellen Stand. Plätze stehen in fester Reihenfolge: 1 Torwart, dann Abwehr, Mittelfeld und
/// Sturm laut Formation - wie die App sie auf dem Spielfeld verteilt. Positionen wie bei
/// <see cref="Player.Position"/>: 1 Torwart, 2 Abwehr, 3 Mittelfeld, 4 Sturm.
/// </summary>
public static class DreamTeamPlanValidator
{
    public const int SlotCount = 11;

    private static readonly Dictionary<int, string> PositionLabels = new()
    {
        [1] = "Torwart",
        [2] = "Abwehr",
        [3] = "Mittelfeld",
        [4] = "Sturm",
    };

    /// <summary>Position je Platz, z. B. 4-4-2 → 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4.</summary>
    public static IReadOnlyList<int> SlotPositions(Formation formation) =>
        [.. DreamTeamOptimizer.Requirements(formation).SelectMany(r => Enumerable.Repeat(r.Position, r.Count))];

    /// <param name="slotPlayerIds">Spieler-Id je Platz, null oder leer = leerer Platz.</param>
    /// <param name="playerPositions">Bekannte Bundesliga-Spieler: Id → Position.</param>
    /// <returns>Deutscher Fehlertext oder null, wenn der Plan passt.</returns>
    public static string? Validate(
        string? formationText,
        long? budget,
        IReadOnlyList<string?>? slotPlayerIds,
        IReadOnlyDictionary<string, int> playerPositions)
    {
        if (!DreamTeamOptimizer.TryParseFormation(formationText, out var formation))
        {
            return $"Unbekannte Formation „{formationText}“. Erlaubt: {string.Join(", ", LineupOptimizer.StandardFormations)}.";
        }

        if (budget is < 0)
        {
            return "Das Budget darf nicht negativ sein.";
        }

        slotPlayerIds ??= [];
        if (slotPlayerIds.Count != SlotCount)
        {
            return $"Der Plan braucht genau {SlotCount} Plätze, nicht {slotPlayerIds.Count}.";
        }

        var filled = slotPlayerIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!).ToList();
        if (filled.Distinct().Count() != filled.Count)
        {
            return "Ein Spieler steht mehrfach im Plan.";
        }

        var positions = SlotPositions(formation);
        for (var i = 0; i < SlotCount; i++)
        {
            var playerId = slotPlayerIds[i];
            if (string.IsNullOrWhiteSpace(playerId))
            {
                continue;
            }

            if (!playerPositions.TryGetValue(playerId, out var actual))
            {
                return $"Spieler {playerId} ist kein aktueller Bundesliga-Spieler.";
            }

            if (actual != positions[i])
            {
                return $"Platz {i + 1} ist für {PositionLabels[positions[i]]}, Spieler {playerId} spielt {PositionLabels.GetValueOrDefault(actual, "?")}.";
            }
        }

        return null;
    }

    /// <summary>
    /// Gespeicherten Plan auf die aktuellen Spieler abbilden: Spieler, die es nicht mehr gibt, die
    /// inzwischen auf einer anderen Position spielen oder doppelt vorkommen, machen ihren Platz frei.
    /// Fehlende Plätze sind leer, überzählige fallen weg.
    /// </summary>
    /// <returns>Spieler-Id je Platz (null = leer) und wie viele gespeicherte Spieler weggefallen sind.</returns>
    public static (IReadOnlyList<string?> SlotPlayerIds, int Removed) Resolve(
        Formation formation,
        IReadOnlyList<string?> savedSlotPlayerIds,
        IReadOnlyDictionary<string, int> playerPositions)
    {
        var positions = SlotPositions(formation);
        var result = new string?[positions.Count];
        var seen = new HashSet<string>();
        var removed = 0;

        for (var i = 0; i < savedSlotPlayerIds.Count; i++)
        {
            var playerId = savedSlotPlayerIds[i];
            if (string.IsNullOrWhiteSpace(playerId))
            {
                continue;
            }

            var fits = i < positions.Count
                && playerPositions.TryGetValue(playerId, out var actual)
                && actual == positions[i]
                && seen.Add(playerId);
            if (fits)
            {
                result[i] = playerId;
            }
            else
            {
                removed++;
            }
        }

        return (result, removed);
    }
}
