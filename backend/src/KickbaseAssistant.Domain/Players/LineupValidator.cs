namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Prüft eine Aufstellung vor dem Speichern bei Kickbase (Phase 4): genau 11 verschiedene Spieler
/// aus dem eigenen Kader, 1 Torwart und Abwehr/Mittelfeld/Sturm passend zur Formation. Positionen
/// wie bei <see cref="Player.Position"/>: 1 Torwart, 2 Abwehr, 3 Mittelfeld, 4 Sturm.
/// </summary>
public static class LineupValidator
{
    public const int LineupSize = 11;

    /// <summary>"4-4-2" → Formation; nur die Standardformationen aus <see cref="LineupOptimizer"/>.</summary>
    public static Formation? ParseFormation(string? text)
    {
        var parts = (text ?? "").Split('-');
        if (parts.Length != 3
            || !int.TryParse(parts[0], out var defenders)
            || !int.TryParse(parts[1], out var midfielders)
            || !int.TryParse(parts[2], out var forwards))
        {
            return null;
        }

        var formation = new Formation(defenders, midfielders, forwards);
        return LineupOptimizer.StandardFormations.Contains(formation) ? formation : null;
    }

    /// <param name="ownPlayerPositions">Eigener Kader: Spieler-Id → Position.</param>
    /// <returns>Deutscher Fehlertext oder null, wenn die Aufstellung passt.</returns>
    public static string? Validate(string? formationText, IReadOnlyList<string>? playerIds, IReadOnlyDictionary<string, int> ownPlayerPositions)
    {
        if (ParseFormation(formationText) is not { } formation)
        {
            return $"Unbekannte Formation \"{formationText}\". Erlaubt: {string.Join(", ", LineupOptimizer.StandardFormations)}.";
        }

        playerIds ??= [];
        if (playerIds.Count != LineupSize)
        {
            return $"Die Aufstellung braucht genau {LineupSize} Spieler, nicht {playerIds.Count}.";
        }

        if (playerIds.Distinct().Count() != playerIds.Count)
        {
            return "Ein Spieler steht mehrfach in der Aufstellung.";
        }

        if (playerIds.FirstOrDefault(id => !ownPlayerPositions.ContainsKey(id)) is { } foreign)
        {
            return $"Spieler {foreign} ist nicht in deinem Kader.";
        }

        var counts = playerIds.GroupBy(id => ownPlayerPositions[id]).ToDictionary(g => g.Key, g => g.Count());
        var required = new (int Position, int Count, string Label)[]
        {
            (1, 1, "Torwart"),
            (2, formation.Defenders, "Abwehr"),
            (3, formation.Midfielders, "Mittelfeld"),
            (4, formation.Forwards, "Sturm"),
        };

        foreach (var (position, count, label) in required)
        {
            var actual = counts.GetValueOrDefault(position);
            if (actual != count)
            {
                return $"{label}: {actual} statt {count} Spieler für {formation}.";
            }
        }

        return null;
    }

    /// <summary>Reihenfolge, die Kickbase erwartet: Torwart, Abwehr, Mittelfeld, Sturm (sonst wie übergeben).</summary>
    public static IReadOnlyList<string> OrderForKickbase(IReadOnlyList<string> playerIds, IReadOnlyDictionary<string, int> positions) =>
        [.. playerIds.Select((id, index) => (id, index)).OrderBy(p => positions.GetValueOrDefault(p.id, 9)).ThenBy(p => p.index).Select(p => p.id)];
}
