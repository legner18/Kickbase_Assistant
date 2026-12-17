namespace KickbaseAssistant.Domain.Leagues;

/// <summary>
/// Welcher Benutzer in welcher Liga spielt. Ligadaten (Transfers, Kader aller Manager, Markt)
/// gibt es pro Liga nur einmal, auch wenn mehrere Benutzer in derselben Liga sind; was "mein" ist
/// (eigener Kader, Kontostand, Markierungen), hängt am Benutzer.
/// </summary>
public class LeagueMember
{
    public long Id { get; set; }

    public required string LeagueId { get; set; }

    /// <summary>Kickbase-User-Id, gleich AppUser.Id und der ManagerId in der Liga.</summary>
    public required string UserId { get; set; }

    /// <summary>false, wenn Kickbase die Liga für diesen Benutzer nicht mehr liefert.</summary>
    public bool IsActive { get; set; } = true;
}
