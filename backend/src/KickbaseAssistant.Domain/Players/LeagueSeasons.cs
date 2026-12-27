namespace KickbaseAssistant.Domain.Players;

/// <param name="Players">So viele Spieler haben in dieser Saison gespeicherte Spieltage.</param>
/// <param name="HasMatches">Mindestens einer davon hat gespielt.</param>
public readonly record struct StoredSeason(string SeasonId, int Players, bool HasMatches);

/// <summary>
/// Laufende und vorige Saison einer Liga. Kickbase zählt die Saisons aller Ligen durch, und bei
/// Neuzugängen stehen auch die ihrer früheren Ligen in der Tabelle. Zur eigenen Liga gehören die, die
/// viele Spieler teilen.
/// </summary>
public readonly record struct LeagueSeasons(string? Current, string? Previous)
{
    /// <param name="seasonHasStarted">Diese Saison ist schon ein Spiel beendet.</param>
    public static LeagueSeasons From(IReadOnlyCollection<StoredSeason> seasons, bool seasonHasStarted)
    {
        if (seasons.Count == 0)
        {
            return default;
        }

        var shared = seasons.Max(season => season.Players) / 2.0;
        var current = seasons.Where(season => season.Players >= shared).MaxBy(season => Number(season.SeasonId));

        // Im Sommer ist die neueste gespeicherte Saison noch die alte.
        if (current.HasMatches && !seasonHasStarted)
        {
            return new LeagueSeasons(null, current.SeasonId);
        }

        var previous = seasons
            .Where(season => Number(season.SeasonId) < Number(current.SeasonId))
            .OrderByDescending(season => season.Players)
            .ThenByDescending(season => Number(season.SeasonId))
            .Select(season => season.SeasonId)
            .FirstOrDefault();
        return new LeagueSeasons(current.SeasonId, previous);
    }

    /// <summary>Beginn der Saison, in der <paramref name="now"/> liegt; im Juli wird nicht gespielt.</summary>
    public static DateTimeOffset StartOf(DateTimeOffset now) =>
        new(StartYear(now), 7, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>2026 für die Saison 2026/27.</summary>
    public static int StartYear(DateTimeOffset now) => now.Month >= 7 ? now.Year : now.Year - 1;

    private static int Number(string seasonId) => int.TryParse(seasonId, out var number) ? number : 0;
}
