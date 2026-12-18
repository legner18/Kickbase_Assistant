namespace KickbaseAssistant.Domain.Players;

/// <summary>
/// One row per player currently listed on a league's transfer market, refreshed in full each
/// scan run (old rows for the league are cleared first - this is a snapshot of "what's on the
/// market right now", not a history log). Score fields are 0-100, equally weighted into
/// OverallScore; see TransferMarketScanJob for the exact formulas.
/// </summary>
public class MarketScanResult
{
    public long Id { get; set; }
    public required string LeagueId { get; set; }
    public required string PlayerId { get; set; }
    public Player? Player { get; set; }

    public int Price { get; set; }
    public int OfferCount { get; set; }

    /// <summary>Null bei Angeboten von Managern: die stehen ohne Frist auf dem Markt.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>Anbietender Manager (Kickbase-User-Id); null, wenn Kickbase selbst anbietet.</summary>
    public string? SellerId { get; set; }
    public string? SellerName { get; set; }

    public double MomentumScore { get; set; }
    public double LineupScore { get; set; }
    public double FixtureScore { get; set; }
    public double OverallScore { get; set; }

    /// <summary>Marktwert-Änderung über 14 Kalendertage (MarketValueChangeCalculator) - null, wenn die Historie dafür nicht reicht.</summary>
    public double? MarketValueChangeAbs { get; set; }
    public double? MarketValueChangePercent { get; set; }

    /// <summary>Marktwert-Änderung seit dem Vortag - null, wenn der Vortag in der Historie fehlt.</summary>
    public double? DayChangeAbs { get; set; }
    public double? DayChangePercent { get; set; }

    public DateTimeOffset ScannedAt { get; set; }
}
