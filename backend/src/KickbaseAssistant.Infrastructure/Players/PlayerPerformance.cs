using KickbaseAssistant.Infrastructure.Kickbase.Dtos;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>Ein Spieltag eines Spielers; ohne Einsatz sind Punkte und Minuten 0.</summary>
public record PlayerMatchday(int Number, int Points, int MinutesPlayed)
{
    /// <summary>Annäherung: Kickbase nennt nur die Minuten, keine Startelf.</summary>
    public bool StartedInLineup => MinutesPlayed >= 60;
}

public record PlayerSeason(string Id, IReadOnlyList<PlayerMatchday> Matchdays)
{
    public bool HasPlayed(int matchdayNumber) => Matchdays.Any(m => m.Number == matchdayNumber && m.MinutesPlayed > 0);
}

/// <summary>
/// Die Leistungsübersicht eines Spielers, wie Kickbase sie liefert, aber eindeutig:
/// <list type="bullet">
/// <item>Jeder Spieltag kommt höchstens einmal vor. Nach einem Vereinswechsel kann Kickbase denselben
/// Spieltag für beide Vereine nennen - dann zählt der mit dem (längeren) Einsatz.</item>
/// <item>Wer aus einem anderen Wettbewerb kommt (etwa aus der 2. Bundesliga), hat im selben Jahr zwei
/// Saisons. Die laufende ist die, die weiter reicht - die andere endet mit dem Wechsel.</item>
/// </list>
/// </summary>
/// <param name="Current">Laufende Saison, immer komplett: künftige Spieltage stehen mit 0 Minuten darin.</param>
/// <param name="Earlier">Frühere Jahre.</param>
/// <param name="ParallelSeasonIds">Saisons desselben Jahres in einem anderen Wettbewerb, siehe oben.</param>
/// <param name="DoubledMatchdays">So viele doppelte Spieltage wurden zusammengeführt.</param>
public record PlayerPerformance(
    PlayerSeason? Current, IReadOnlyList<PlayerSeason> Earlier, IReadOnlyList<string> ParallelSeasonIds, int DoubledMatchdays)
{
    public static PlayerPerformance From(IReadOnlyList<KickbasePlayerPerformanceSeasonDto> response)
    {
        var doubledMatchdays = 0;
        var seasons = new List<(PlayerSeason Season, int StartYear)>();
        foreach (var parts in response.GroupBy(season => season.SeasonId))
        {
            var entries = parts.SelectMany(season => season.Matchdays).Where(matchday => matchday.Day > 0).ToList();
            var matchdays = entries
                .Select(entry => new PlayerMatchday(entry.Day, entry.Points ?? 0, ParseMinutes(entry.MinutesPlayedRaw)))
                .GroupBy(matchday => matchday.Number)
                .Select(same => same.MaxBy(matchday => (matchday.MinutesPlayed, matchday.Points))!)
                .OrderBy(matchday => matchday.Number)
                .ToList();
            doubledMatchdays += entries.Count - matchdays.Count;
            seasons.Add((new PlayerSeason(parts.Key, matchdays), ParseStartYear(parts.First().SeasonLabel)));
        }

        if (seasons.Count == 0)
        {
            return new PlayerPerformance(null, [], [], 0);
        }

        var (current, currentYear) = seasons
            .OrderByDescending(season => season.StartYear)
            .ThenByDescending(season => season.Season.Matchdays.LastOrDefault()?.Number ?? 0)
            .ThenByDescending(season => int.TryParse(season.Season.Id, out var number) ? number : 0)
            .First();
        var others = seasons.Where(season => season.Season.Id != current.Id).ToLookup(season => season.StartYear == currentYear && currentYear > 0);

        return new PlayerPerformance(
            current,
            [.. others[false].Select(season => season.Season)],
            [.. others[true].Select(season => season.Season.Id)],
            doubledMatchdays);
    }

    private static int ParseMinutes(string? raw) =>
        raw is not null && int.TryParse(raw.TrimEnd('\''), out var minutes) ? minutes : 0;

    /// <summary>"2026/2027" → 2026, sonst 0.</summary>
    private static int ParseStartYear(string label) =>
        label.Length >= 4 && int.TryParse(label.AsSpan(0, 4), out var year) ? year : 0;
}
