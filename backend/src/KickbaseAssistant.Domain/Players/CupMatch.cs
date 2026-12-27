namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Spiel eines Bundesligisten im DFB-Pokal oder Europapokal, nur für die Belastung unter der Woche.
/// CupMatchesJob schreibt die Tabelle komplett neu (Quelle: OpenLigaDB).
/// </summary>
public class CupMatch
{
    public long Id { get; set; }

    /// <summary>Kickbases Vereins-Id.</summary>
    public required string TeamId { get; set; }
    public required string Competition { get; set; }
    public required string OpponentName { get; set; }
    public DateTimeOffset KickoffAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
