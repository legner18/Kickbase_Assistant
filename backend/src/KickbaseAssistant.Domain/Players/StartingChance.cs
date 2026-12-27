namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Startelf-Wahrscheinlichkeit in den fünf Stufen von Kickbase. Die Zahlen sind fest: so stehen
/// sie in der Datenbank (<see cref="LineupPrediction.StartProbability"/>) und so gehen sie als
/// "startProbability" an die Apps. Je größer die Zahl, desto schlechter die Aussicht.
/// </summary>
public enum StartingChance
{
    /// <summary>Wird sicher in der Startelf erwartet.</summary>
    Certain = 1,

    /// <summary>Wird in der Startelf erwartet, ein Wechsel ist aber möglich.</summary>
    Expected = 2,

    /// <summary>Könnte starten, wenn er fit ist und die Position nicht umkämpft ist.</summary>
    Uncertain = 3,

    /// <summary>Kein Thema für die Startelf.</summary>
    Unlikely = 4,

    /// <summary>Fällt aus (verletzt, gesperrt, nicht im Kader).</summary>
    RuledOut = 5,
}

/// <summary>Platz eines Spielers in LigaInsiders voraussichtlicher Aufstellung.</summary>
/// <param name="IndexInSlot">0 = Favorit für die Position, 1 = erste Alternative usw.</param>
/// <param name="CandidatesInSlot">Kandidaten für die Position; 1 = unumstritten.</param>
/// <param name="IconLabel">Status-Icon wie "Angeschlagen"; null oder leer = keins.</param>
public readonly record struct PredictedLineupSpot(int IndexInSlot, int CandidatesInSlot, string? IconLabel);

/// <param name="Chance">Stufe wie bei Kickbase.</param>
/// <param name="Status">Alter Status für Optimierer, Dreamteam, Live-Hochrechnung und Web-App.</param>
/// <param name="Reason">Icon oder Grund laut LigaInsider ("Rote Karte"); null, wenn keiner da ist.</param>
public readonly record struct StartingChanceAssessment(StartingChance Chance, LineupStatus Status, string? Reason);

/// <summary>
/// Stuft einen Spieler nach LigaInsider in Kickbases fünf Stufen ein.
///
/// Steht er in der voraussichtlichen Aufstellung (die Vereinsseite gewinnt immer): unumstritten
/// sicher, als Favorit einer umkämpften Position erwartet, als erste Alternative unsicher, sonst
/// unwahrscheinlich. Ein Ausfall-Icon (Verletzt, Gesperrt, Aufbautraining) heißt "fällt aus"; jedes
/// andere Icon (Angeschlagen, Fraglich, Rotationsgefahr oder ein unbekanntes) höchstens "unsicher".
///
/// Fehlt er in der Aufstellung, zählt die Seite der Verletzten und Gesperrten: Verletzung,
/// Aufbautraining, Sperre oder "Nicht im Kader" heißt "fällt aus", jeder andere Grund (etwa
/// "Schwerer angeschlagen") "unwahrscheinlich". Ganz ohne Eintrag ist er unwahrscheinlich.
///
/// Der alte <see cref="LineupStatus"/> wird daraus abgeleitet, damit bestehende Auswertungen
/// unverändert weiterlaufen: sicher/erwartet = Starting, unsicher = Doubtful mit Icon und sonst
/// Bench, unwahrscheinlich = Bench, fällt aus = Out.
/// </summary>
public static class StartingChanceCalculator
{
    private static readonly HashSet<string> RuledOutIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Verletzt", "Verletzung", "Gesperrt", "Aufbautraining",
    };

    private static readonly HashSet<string> DoubtfulIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Angeschlagen", "Fraglich", "Rotationsgefahr",
    };

    private static readonly HashSet<string> RuledOutReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Verletzung", "Aufbautraining", "Rote Karte", "Gelb-Rote Karte", "5. Gelbe Karte", "Nicht im Kader",
    };

    /// <summary>Bekannte Gründe auf der Verletzten-Seite, die keinen sicheren Ausfall bedeuten.</summary>
    private static readonly HashSet<string> OtherKnownReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        "Schwerer angeschlagen",
    };

    /// <param name="lineupSpot">Platz in der voraussichtlichen Aufstellung; null = nicht darin.</param>
    /// <param name="injuryListReason">Grund auf der Verletzten-Seite; null = dort nicht aufgeführt.</param>
    public static StartingChanceAssessment Assess(PredictedLineupSpot? lineupSpot, string? injuryListReason)
    {
        if (lineupSpot is { } spot)
        {
            return FromLineup(spot);
        }

        return injuryListReason is null
            ? new StartingChanceAssessment(StartingChance.Unlikely, LineupStatus.Bench, null)
            : FromInjuryList(injuryListReason);
    }

    public static StartingChanceAssessment FromLineup(PredictedLineupSpot spot)
    {
        var icon = Clean(spot.IconLabel);
        if (icon is not null && RuledOutIcons.Contains(icon))
        {
            return new StartingChanceAssessment(StartingChance.RuledOut, LineupStatus.Out, icon);
        }

        var byRank = spot.CandidatesInSlot <= 1
            ? StartingChance.Certain
            : spot.IndexInSlot switch
            {
                <= 0 => StartingChance.Expected,
                1 => StartingChance.Uncertain,
                _ => StartingChance.Unlikely,
            };
        if (icon is null)
        {
            return new StartingChanceAssessment(byRank, ToLineupStatus(byRank, flagged: false), null);
        }

        var chance = Worse(byRank, StartingChance.Uncertain);
        return new StartingChanceAssessment(chance, ToLineupStatus(chance, flagged: true), icon);
    }

    public static StartingChanceAssessment FromInjuryList(string? reason)
    {
        var cleaned = Clean(reason);
        var chance = cleaned is not null && RuledOutReasons.Contains(cleaned)
            ? StartingChance.RuledOut
            : StartingChance.Unlikely;
        return new StartingChanceAssessment(chance, ToLineupStatus(chance, flagged: false), cleaned);
    }

    /// <summary>
    /// Stufe nach der offiziellen Startelf: Wer drinsteht, spielt sicher. Wer fehlt, sitzt
    /// vermutlich auf der Bank - außer er fiel laut voriger Prognose schon aus, dann bleibt es dabei.
    /// </summary>
    /// <param name="latestStatus">Status der neuesten Prognose vor der Startelf; null = keine.</param>
    public static StartingChanceAssessment FromOfficialLineup(bool inStartingEleven, LineupStatus? latestStatus)
    {
        if (inStartingEleven)
        {
            return new StartingChanceAssessment(StartingChance.Certain, LineupStatus.Starting, null);
        }

        return latestStatus == LineupStatus.Out
            ? new StartingChanceAssessment(StartingChance.RuledOut, LineupStatus.Out, null)
            : new StartingChanceAssessment(StartingChance.Unlikely, LineupStatus.Bench, null);
    }

    /// <param name="flagged">Ob ein Status-Icon die Stufe gedrückt hat (nur für "unsicher" wichtig).</param>
    public static LineupStatus ToLineupStatus(StartingChance chance, bool flagged) => chance switch
    {
        StartingChance.Certain or StartingChance.Expected => LineupStatus.Starting,
        StartingChance.Uncertain => flagged ? LineupStatus.Doubtful : LineupStatus.Bench,
        StartingChance.RuledOut => LineupStatus.Out,
        _ => LineupStatus.Bench,
    };

    /// <summary>
    /// Verschlechterung, bei der Aufstellungs-Wächter und Verkaufs-Alarm melden: nur von "Startelf"
    /// zu etwas anderem. Ohne vorherige Prognose oder von Bank zu Startelf passiert nichts; neue
    /// Ausfälle meldet der Wächter zusätzlich (<see cref="ShouldNotify"/>).
    /// </summary>
    public static bool IsDowngrade(LineupStatus? previous, LineupStatus current) =>
        previous == LineupStatus.Starting && current != LineupStatus.Starting;

    /// <summary>
    /// Meldung des Aufstellungs-Wächters: jede Verschlechterung wie oben und zusätzlich, wenn ein
    /// Spieler neu ausfällt (z. B. von "angeschlagen" zu "verletzt") - das ist auch ohne
    /// Startelf-Platz eine Nachricht wert. Ohne vorherige Prognose meldet sie nichts.
    /// </summary>
    public static bool ShouldNotify(LineupStatus? previous, LineupStatus current) =>
        IsDowngrade(previous, current)
        || (previous is not null && previous != LineupStatus.Out && current == LineupStatus.Out);

    /// <summary>Startwahrscheinlichkeit eines Spielers, zu dem es keine Prognose gibt.</summary>
    public const double UnknownProbability = 0.5;

    /// <summary>
    /// Startwahrscheinlichkeit 0-1. Die einzige Umrechnung: erwartete Punkte (Aufstellung, Dreamteam,
    /// Verkaufsplaner, Live-Hochrechnung) und Transfermarkt-Scanner rechnen beide damit.
    /// </summary>
    /// <param name="chance">Stufe der Prognose; null bei Zeilen vom alten Scraper, dann zählt der Status.</param>
    public static double Probability(StartingChance? chance, LineupStatus status) => chance switch
    {
        StartingChance.Certain => 1.0,
        StartingChance.Expected => 0.8,
        StartingChance.Uncertain => 0.5,
        StartingChance.Unlikely => 0.2,
        StartingChance.RuledOut => 0.0,
        _ => status switch
        {
            LineupStatus.Starting => 1.0,
            LineupStatus.Doubtful => 0.5,
            LineupStatus.Bench => 0.2,
            LineupStatus.Out => 0.0,
            _ => UnknownProbability,
        },
    };

    /// <summary>Teilwert "Aufstellung" im Transfermarkt-Scanner, 0-100.</summary>
    public static double LineupScore(double probability) => probability * 100;

    /// <summary>Kurzer Text für Push und Verkaufs-Alarm.</summary>
    public static string Label(StartingChance chance) => chance switch
    {
        StartingChance.Certain => "sicher in der Startelf",
        StartingChance.Expected => "voraussichtlich in der Startelf",
        StartingChance.Uncertain => "Startelf unsicher",
        StartingChance.Unlikely => "vermutlich Bank",
        StartingChance.RuledOut => "fällt aus",
        _ => chance.ToString(),
    };

    /// <summary>Ob ein Status-Icon der Aufstellung bekannt ist; unbekannte zählen wie "Fraglich".</summary>
    public static bool IsKnownIcon(string? label) =>
        Clean(label) is { } icon && (RuledOutIcons.Contains(icon) || DoubtfulIcons.Contains(icon));

    /// <summary>Ob ein Grund der Verletzten-Seite bekannt ist; unbekannte zählen als "unwahrscheinlich".</summary>
    public static bool IsKnownInjuryReason(string? reason) =>
        Clean(reason) is { } cleaned && (RuledOutReasons.Contains(cleaned) || OtherKnownReasons.Contains(cleaned));

    private static StartingChance Worse(StartingChance first, StartingChance second) =>
        (StartingChance)Math.Max((int)first, (int)second);

    private static string? Clean(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
