namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Schätzt aus Kickbases Spielereignissen, wie viele Tore die Abschlüsse eines Spielers wert waren
/// (ein grobes "xG"): jeder Abschluss 0,10, jede vergebene Großchance 0,35. Elfmeter zählen getrennt.
/// </summary>
public static class ChanceQuality
{
    private const double ShotValue = 0.10;
    private const double BigChanceValue = 0.35;

    private const int BigChanceMissed = 4090;

    /// <summary>Tor als Mittelfeldspieler, Abwehrspieler und Stürmer; ein Elfmetertor steht hier nicht.</summary>
    private static readonly int[] Goals = [4288, 4291, 4294];

    /// <summary>Aufs Tor, Latte, Pfosten, knapp und weit vorbei, geblockt.</summary>
    private static readonly int[] Shots = [4216, 4057, 4060, 4063, 4351, 4354, 4357];

    /// <summary>Elfmeter verwandelt und (zweimal) verschossen.</summary>
    public static readonly IReadOnlyList<int> Penalties = [4045, 4051, 4054];

    /// <summary>Alle Ereignisarten, die hier und für die Elfmeter gebraucht werden.</summary>
    public static readonly IReadOnlyList<int> EventTypes = [.. Goals, .. Shots, BigChanceMissed, .. Penalties];

    /// <summary>Tore minus erwartete Tore eines Spiels.</summary>
    /// <param name="countByEventType">Anzahl je Ereignisart (EventTypeId), zurückgenommene schon abgezogen.</param>
    public static double LuckyGoals(IReadOnlyDictionary<int, int> countByEventType)
    {
        var bigChances = Count([BigChanceMissed]);
        return Count(Goals) - (ShotValue * Math.Max(0, Count(Shots) - bigChances) + BigChanceValue * bigChances);

        int Count(IEnumerable<int> types) => types.Sum(type => countByEventType.GetValueOrDefault(type));
    }
}
