namespace KickbaseAssistant.Domain.News;

public class LigaInsiderNewsItem
{
    /// <summary>LigaInsiders eigene News-ID (letzte Zahl in der URL), nicht von der Datenbank vergeben.</summary>
    public long Id { get; set; }
    public required string Title { get; set; }
    public required string Url { get; set; }
    public string? PlayerName { get; set; }
    public string? TeamName { get; set; }
    public string? Category { get; set; }

    /// <summary>Kickbase-ID des Spielers, falls er eindeutig zugeordnet werden konnte.</summary>
    public string? PlayerId { get; set; }
    public DateTimeOffset FirstSeenAt { get; set; }
}
