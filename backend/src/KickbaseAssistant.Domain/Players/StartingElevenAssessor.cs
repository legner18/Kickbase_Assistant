namespace KickbaseAssistant.Domain.Players;

/// <param name="Assessments">Stufe je Kickbase-Spieler-Id; null, wenn die Startelf nicht verwendbar ist.</param>
/// <param name="Unmatched">Namen der Startelf ohne eindeutigen Kickbase-Spieler.</param>
/// <param name="Conflicts">Mehrdeutige Fälle als Text fürs Log.</param>
public sealed record StartingElevenResult(
    IReadOnlyDictionary<string, StartingChanceAssessment>? Assessments,
    IReadOnlyList<string> Unmatched,
    IReadOnlyList<string> Conflicts);

/// <summary>
/// Stuft alle Kickbase-Spieler eines Vereins nach seiner offiziellen Startelf ein (siehe
/// <see cref="StartingChanceCalculator.FromOfficialLineup"/>). Verwendbar ist die Startelf nur, wenn
/// es genau elf Namen sind und jeder eindeutig einem anderen Spieler des Vereins zugeordnet wird
/// (<see cref="LineupPlayerMatcher"/>, wie beim Scrape der Vereinsseite) - sonst stünde ein Starter,
/// den der Abgleich verfehlt, fälschlich als Bank da.
/// </summary>
public static class StartingElevenAssessor
{
    public const int Size = 11;

    /// <param name="players">Alle Kickbase-Spieler des Vereins, die zählen.</param>
    /// <param name="startingEleven">Die Namen der Startelf, wie LigaInsider sie schreibt ("S. El Mala").</param>
    /// <param name="latestStatuses">Status der neuesten Prognose je Spieler-Id, soweit vorhanden.</param>
    public static StartingElevenResult Assess(
        IReadOnlyList<NamedPlayer> players,
        IReadOnlyList<string> startingEleven,
        IReadOnlyDictionary<string, LineupStatus> latestStatuses)
    {
        var assignment = LineupPlayerMatcher.Assign(players, startingEleven, name => name, _ => null);
        if (startingEleven.Count != Size
            || assignment.ByPlayerId.Count != Size
            || assignment.Unmatched.Count > 0
            || assignment.Conflicts.Count > 0)
        {
            return new StartingElevenResult(null, assignment.Unmatched, assignment.Conflicts);
        }

        var assessments = new Dictionary<string, StartingChanceAssessment>();
        foreach (var player in players)
        {
            LineupStatus? latest = latestStatuses.TryGetValue(player.Id, out var status) ? status : null;
            assessments[player.Id] = StartingChanceCalculator.FromOfficialLineup(assignment.ByPlayerId.ContainsKey(player.Id), latest);
        }

        return new StartingElevenResult(assessments, [], []);
    }
}
