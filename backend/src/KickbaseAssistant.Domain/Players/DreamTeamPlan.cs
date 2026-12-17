namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// Gespeicherter Dreamteam-Plan (Phase 5): die von Hand zusammengestellte Elf samt Formation und
/// Budget, damit sie einen Neustart der App übersteht und auf allen Geräten gleich aussieht.
/// Reine Planung - geht nie an Kickbase. Höchstens ein Plan je Benutzer und Liga.
/// </summary>
public class DreamTeamPlan
{
    public const int MaxFormationLength = 10;

    public long Id { get; set; }

    /// <summary>Benutzer (Kickbase-User-Id), dem die Zeile gehört.</summary>
    public required string UserId { get; set; }
    public required string LeagueId { get; set; }

    /// <summary>"4-4-2" usw., nur Standard-Formationen.</summary>
    public required string Formation { get; set; }

    /// <summary>Höchstens so viel Marktwert in €; null = ohne Grenze.</summary>
    public long? Budget { get; set; }

    /// <summary>
    /// Budget "Mein Wert" (Teamwert + Kontostand): <see cref="Budget"/> ist dann nur der Wert beim
    /// Speichern, die App rechnet mit dem aktuellen.
    /// </summary>
    public bool UseOwnBudget { get; set; }

    public bool IncludeInjured { get; set; }

    /// <summary>
    /// Spieler-Id je Platz in der Reihenfolge aus <see cref="DreamTeamPlanValidator.SlotPositions"/>:
    /// Torwart, Abwehr, Mittelfeld, Sturm. Leerer Text = leerer Platz (keine null-Elemente im
    /// Postgres-Array, siehe <see cref="EmptySlot"/>).
    /// </summary>
    public string[] SlotPlayerIds { get; set; } = [];

    public const string EmptySlot = "";

    public DateTimeOffset UpdatedAt { get; set; }
}
