namespace KickbaseAssistant.Domain.Players;

public enum SetPieceKind
{
    Penalty,
    Corner,
    FreeKick,
}

/// <summary>
/// Wer bei einem Verein Elfmeter, Ecken und direkte Freistöße schießt, laut LigaInsiders Übersicht der
/// Standardschützen. SetPieceTakersJob schreibt die Tabelle komplett neu.
/// </summary>
public class SetPieceTaker
{
    public long Id { get; set; }
    public required string PlayerId { get; set; }
    public Player? Player { get; set; }
    public SetPieceKind Kind { get; set; }

    /// <summary>Hauptschütze; sonst nur ein Kandidat.</summary>
    public bool IsMain { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
