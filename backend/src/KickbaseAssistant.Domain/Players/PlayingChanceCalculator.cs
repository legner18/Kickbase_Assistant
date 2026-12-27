namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Rechnet die Startelf-Stufe in Einsatzchancen um. Gemessen am 14. Spieltag der Saison 2026/27
/// (403 Spieler, Stand zwei Stunden vor dem Anpfiff): Wer "sicher" startet, spielte zu 90 %
/// mindestens 60 Minuten, "unwahrscheinlich" nur zu 4 % - kam aber in 28 % der Spiele von der Bank.
///
/// Der Transfermarkt-Scanner rechnet weiter mit <see cref="StartingChanceCalculator.Probability"/>.
/// </summary>
public static class PlayingChanceCalculator
{
    public const int RecentMatchdays = 5;

    private static readonly PlayingChance RuledOut = new(0, 0);

    /// <summary>Chancen je Zahl langer Einsätze in den letzten fünf Spielen, wenn LigaInsider nichts sagt.</summary>
    private static readonly PlayingChance[] ByRecentLongMatches =
    [
        new(0.08, 0.21), new(0.29, 0.32), new(0.48, 0.23), new(0.58, 0.22), new(0.70, 0.14), new(0.86, 0.07),
    ];

    /// <summary>Diese Saison noch ohne Einsatz.</summary>
    private static readonly PlayingChance NeverPlayed = new(0.03, 0.08);

    /// <param name="official">Die Startelf dieses Spiels ist schon bekannt gegeben.</param>
    public static PlayingChance FromPrediction(StartingChance chance, bool official = false) => chance switch
    {
        StartingChance.Certain when official => new(0.95, 0.05),
        StartingChance.Certain => new(0.90, 0.08),
        StartingChance.Expected => new(0.80, 0.12),
        StartingChance.Uncertain => new(0.40, 0.35),
        StartingChance.Unlikely => new(official ? 0 : 0.05, 0.28),
        _ => RuledOut,
    };

    /// <summary>
    /// Ohne Prognose von LigaInsider: nach den letzten <see cref="RecentMatchdays"/> Spielen des Vereins.
    /// Vor dem ersten Spieltag zählt der Anteil langer Einsätze der Vorsaison.
    /// </summary>
    /// <param name="season">Alle Einsätze der laufenden Saison.</param>
    /// <param name="recentMatchdays">Die letzten beendeten Spieltage des Vereins, höchstens fünf.</param>
    /// <param name="previousSeasonMatches">Lange Einsätze der Vorsaison.</param>
    public static PlayingChance FromRecentMatches(
        IReadOnlyList<SeasonMatch> season, IReadOnlyCollection<int> recentMatchdays, int previousSeasonMatches, bool injured)
    {
        if (injured)
        {
            return RuledOut;
        }

        if (recentMatchdays.Count == 0)
        {
            return ByShare(previousSeasonMatches / 34.0);
        }

        return season.Count == 0
            ? NeverPlayed
            : ByShare(season.Count(match => match.PlayedLong && recentMatchdays.Contains(match.MatchdayNumber)) / (double)recentMatchdays.Count);
    }

    /// <summary>Nach einem Pokal- oder Europapokalspiel unter der Woche wird etwas öfter gewechselt.</summary>
    public static PlayingChance AfterMidweekMatch(PlayingChance chance) =>
        new(chance.Long * 0.97, chance.Short + chance.Long * 0.03);

    private static PlayingChance ByShare(double share) =>
        ByRecentLongMatches[(int)Math.Round(Math.Clamp(share, 0, 1) * RecentMatchdays)];
}
