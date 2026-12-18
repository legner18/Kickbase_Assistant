namespace KickbaseAssistant.Domain.Market;

public enum PreparedBidStatus
{
    /// <summary>Gespeichert, noch nicht an Kickbase geschickt.</summary>
    Prepared,

    /// <summary>Von Kickbase angenommen.</summary>
    Sent,

    /// <summary>Abschicken ist gescheitert, siehe <see cref="PreparedBid.Error"/>.</summary>
    Failed,
}

/// <summary>
/// Vorbereitetes Gebot (Phase 4): der Benutzer legt Gebote in Ruhe an und schickt sie später
/// gesammelt ab - immer selbst ausgelöst, nie von einem Job. Eindeutig je Benutzer, Liga und Spieler.
/// </summary>
public class PreparedBid
{
    public const int MaxErrorLength = 500;

    public long Id { get; set; }

    /// <summary>Benutzer (Kickbase-User-Id), dem die Zeile gehört.</summary>
    public required string UserId { get; set; }
    public required string LeagueId { get; set; }
    public required string PlayerId { get; set; }
    public int Price { get; set; }
    public PreparedBidStatus Status { get; set; } = PreparedBidStatus.Prepared;
    public string? Error { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }

    /// <summary>Neuer Preis: das Gebot ist wieder offen, auch wenn es schon abgeschickt war.</summary>
    public void ChangePrice(int price)
    {
        Price = price;
        Status = PreparedBidStatus.Prepared;
        Error = null;
        SentAt = null;
    }

    public void MarkSent(DateTimeOffset now)
    {
        Status = PreparedBidStatus.Sent;
        Error = null;
        SentAt = now;
    }

    public void MarkFailed(string error)
    {
        Status = PreparedBidStatus.Failed;
        Error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        SentAt = null;
    }
}
