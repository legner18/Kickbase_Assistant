using System.Globalization;
using KickbaseAssistant.Domain.Players;

namespace KickbaseAssistant.Domain.Leagues;

/// <summary>Stand eines aufgestellten Spielers am laufenden Spieltag.</summary>
public enum LivePlayerState
{
    /// <summary>Sein Spiel läuft und er steht in den Live-Punkten.</summary>
    Running,
    /// <summary>Sein Spiel ist vorbei, die Punkte stehen fest.</summary>
    Finished,
    /// <summary>Sein Spiel hat noch nicht begonnen.</summary>
    NotStarted,
    /// <summary>Sein Spiel läuft oder ist vorbei, er taucht aber nicht in den Live-Punkten auf
    /// (nicht in der Startelf bzw. nicht eingesetzt).</summary>
    NotPlaying,
    /// <summary>Sein Verein hat an diesem Spieltag kein Spiel (oder es ist unbekannt).</summary>
    NoMatch,
}

/// <summary>Eingaben für die Hochrechnung eines aufgestellten Spielers.</summary>
/// <param name="MatchStatus">Status seines Spiels; null, wenn kein Spiel bekannt ist.</param>
/// <param name="PlayedMinutes">Gespielte Minuten des Spiels (0-90), nur bei laufendem Spiel nötig.</param>
/// <param name="LivePoints">Punkte laut Live-Spiel; null, wenn er dort (noch) nicht auftaucht.</param>
/// <param name="AveragePoints">Ø-Punkte pro Spiel in der Saison.</param>
/// <param name="StartProbability">Startchance 0-1 laut LigaInsider; null, wenn unbekannt.</param>
/// <param name="Injured">Laut Kickbase verletzt - zählt bei unbekannter Startchance als 0.</param>
/// <param name="LeftPitch">Ausgewechselt oder vom Platz gestellt - bekommt keine Restpunkte mehr.</param>
public readonly record struct LivePlayerInput(
    LiveMatchStatus? MatchStatus,
    int PlayedMinutes,
    int? LivePoints,
    double AveragePoints,
    double? StartProbability,
    bool Injured = false,
    bool LeftPitch = false);

/// <summary>Ergebnis für einen Spieler: aktuelle Punkte plus erwartete Restpunkte.</summary>
public readonly record struct LivePlayerProjection(LivePlayerState State, int Points, double ExpectedRemaining)
{
    public int ProjectedPoints => Points + (int)Math.Round(ExpectedRemaining, MidpointRounding.AwayFromZero);
}

/// <summary>Ergebnis für einen Manager.</summary>
public readonly record struct LiveManagerProjection(int Points, int ProjectedPoints);

/// <summary>
/// Phase 5 "Live-Hochrechnung": schätzt, mit wie vielen Punkten ein Manager den Spieltag beendet.
/// Bewusst einfach und erklärbar, nur aus Daten, die schon in der DB liegen:
/// <list type="bullet">
/// <item>Spiel beendet → Punkte stehen fest.</item>
/// <item>Spiel läuft → aktuelle Punkte + Ø-Punkte pro Minute (Saison-Ø / 90) × Restminuten. Die
/// Restpunkte sind so nie größer als ein ganzer Ø-Spieltag. Wer ausgewechselt oder vom Platz
/// gestellt ist, bekommt keine mehr.</item>
/// <item>Spiel offen → Ø-Punkte × Startchance (LigaInsider, falls bekannt; sonst 1, bei
/// Verletzung 0).</item>
/// <item>Nicht eingesetzt oder kein Spiel → 0, keine Restpunkte.</item>
/// </list>
/// Erwartete Restpunkte sind nie negativ: ein negativer Saison-Ø zählt als 0.
/// Bankspieler zählen bei Kickbase nicht und gehören deshalb gar nicht erst in die Rechnung.
/// </summary>
public static class LiveProjectionCalculator
{
    public const int MatchMinutes = 90;

    /// <summary>Annahme für die Halbzeitpause, wenn die Minute aus der Anstoßzeit geschätzt wird.</summary>
    private const int HalfTimeBreakMinutes = 15;

    public static LivePlayerProjection ProjectPlayer(LivePlayerInput input)
    {
        var average = Math.Max(0, input.AveragePoints);

        switch (input.MatchStatus)
        {
            case null:
                return new LivePlayerProjection(LivePlayerState.NoMatch, 0, 0);

            case LiveMatchStatus.NotStarted:
                var probability = input.StartProbability ?? (input.Injured ? 0 : 1);
                return new LivePlayerProjection(
                    LivePlayerState.NotStarted, input.LivePoints ?? 0, average * Math.Clamp(probability, 0, 1));

            case LiveMatchStatus.Live when input.LivePoints is { } livePoints:
                var remainingMinutes = input.LeftPitch ? 0 : MatchMinutes - Math.Clamp(input.PlayedMinutes, 0, MatchMinutes);
                return new LivePlayerProjection(LivePlayerState.Running, livePoints, average / MatchMinutes * remainingMinutes);

            case LiveMatchStatus.Finished when input.LivePoints is { } finalPoints:
                return new LivePlayerProjection(LivePlayerState.Finished, finalPoints, 0);

            default:
                return new LivePlayerProjection(LivePlayerState.NotPlaying, 0, 0);
        }
    }

    /// <summary>
    /// Summe der aufgestellten Spieler. Wertet Kickbase den Spieltag für den Manager nicht
    /// (<paramref name="pointsCounted"/> = false), gelten wie in LiveManagersController die Punkte
    /// von Kickbase, und es wird nichts hochgerechnet.
    /// </summary>
    public static LiveManagerProjection ProjectManager(
        IEnumerable<LivePlayerProjection> lineup, bool pointsCounted, int kickbasePoints)
    {
        if (!pointsCounted)
        {
            return new LiveManagerProjection(kickbasePoints, kickbasePoints);
        }

        var players = lineup.ToList();
        return new LiveManagerProjection(players.Sum(p => p.Points), players.Sum(p => p.ProjectedPoints));
    }

    /// <summary>
    /// Gespielte Minuten eines laufenden Spiels (0-90). Nimmt die führende Zahl der Kickbase-Minute
    /// ("67", "45+2" → 45); fehlt sie, wird aus der Anstoßzeit geschätzt (abzüglich Halbzeitpause).
    /// </summary>
    public static int PlayedMinutes(string? minute, DateTimeOffset kickoffAt, DateTimeOffset now)
    {
        var digits = new string((minute ?? "").Trim().TakeWhile(char.IsAsciiDigit).ToArray());
        if (digits.Length > 0 && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
        {
            return Math.Clamp(parsed, 0, MatchMinutes);
        }

        var elapsed = (int)Math.Floor((now - kickoffAt).TotalMinutes);
        var halfTime = MatchMinutes / 2;
        var played = elapsed <= halfTime
            ? elapsed
            : elapsed <= halfTime + HalfTimeBreakMinutes
                ? halfTime
                : elapsed - HalfTimeBreakMinutes;
        return Math.Clamp(played, 0, MatchMinutes);
    }

    /// <summary>Platz je Wert, absteigend; gleiche Werte teilen sich den Platz (1, 2, 2, 4).</summary>
    public static IReadOnlyList<int> Ranks(IReadOnlyList<int> values) =>
        values.Select(value => values.Count(other => other > value) + 1).ToList();
}
