namespace KickbaseAssistant.Domain.Leagues;

/// <summary>
/// Eine Kickbase-Liga, einmal pro Liga, egal wie viele Benutzer darin spielen (siehe
/// <see cref="LeagueMember"/>). IsActive: mindestens ein Benutzer ist noch Mitglied.
/// </summary>
public class League
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string CompetitionId { get; set; }
    public bool IsActive { get; set; } = true;
}
