using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

[ApiController]
[Route("api/leagues/{leagueId}/market-scan")]
public class MarketScanController(AppDbContext dbContext, PointsForecastService forecastService) : ControllerBase
{
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public record MarketEntry
    {
        public required string PlayerId { get; init; }
        public required string PlayerName { get; init; }
        public required string TeamId { get; init; }
        public string? TeamName { get; init; }
        public int Position { get; init; }
        public int Price { get; init; }
        public int OfferCount { get; init; }

        /// <summary>Null bei Angeboten von Managern: die stehen ohne Frist auf dem Markt.</summary>
        public DateTimeOffset? ExpiresAt { get; init; }

        /// <summary>
        /// Das letzte Marktwert-Update (22 Uhr) vor dem Ablauf; null, wenn bis dahin keines mehr kommt. Wo es
        /// sich in der nach Ablauf sortierten Liste ändert, ziehen die Apps die Linie "Marktwert-Update".
        /// </summary>
        public DateTimeOffset? LastValueUpdateAt { get; init; }

        public double MomentumScore { get; init; }
        public double LineupScore { get; init; }
        public double FixtureScore { get; init; }
        public double OverallScore { get; init; }
        public double? MarketValueChangeAbs { get; init; }
        public double? MarketValueChangePercent { get; init; }
        public double? DayChangeAbs { get; init; }
        public double? DayChangePercent { get; init; }

        /// <summary>
        /// Letzte Tagesänderung aus den täglichen Marktwert-Schnappschüssen, wie "MW heute" im Kader.
        /// Unabhängig davon, ob der Scan vor oder nach Kickbases Update lief.
        /// </summary>
        public int? LatestMarketValueChange { get; init; }
        public int? StartProbability { get; init; }

        /// <summary>Punkte-Prognose fürs nächste Spiel. Steht nur daneben: <see cref="OverallScore"/> rechnet ohne sie.</summary>
        public ForecastResponse? Forecast { get; init; }

        /// <summary>Anbietender Manager; null, wenn Kickbase selbst anbietet.</summary>
        public string? OwnerManagerName { get; init; }

        /// <summary>Von mir angeboten.</summary>
        public bool IsMine { get; init; }

        /// <summary>Mein offenes Gebot.</summary>
        public int? OwnOfferPrice { get; init; }
        public DateTimeOffset ScannedAt { get; init; }
    }

    /// <param name="openEnded">
    /// Auch Angebote ohne Ablauf (von Managern). Ohne den Parameter fehlen sie: Android-Apps bis 1.63
    /// rechnen bei jedem Eintrag mit einer Ablaufzeit.
    /// </param>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<MarketEntry>>> GetScan(string leagueId, CancellationToken ct, bool openEnded = false)
    {
        // Abgelaufene Angebote bleiben bis zum nächsten Scan in der Tabelle, sind aber nicht mehr kaufbar.
        var now = DateTimeOffset.UtcNow;
        var userId = User.UserId();
        var startProbabilities = dbContext.CurrentStartProbabilities(now);
        var entries = await dbContext.MarketScanResults
            .Where(r => r.LeagueId == leagueId && (r.ExpiresAt > now || (openEnded && r.ExpiresAt == null)))
            .OrderByDescending(r => r.OverallScore)
            .Select(r => new MarketEntry
            {
                PlayerId = r.PlayerId,
                PlayerName = r.Player!.Name,
                TeamId = r.Player.TeamId,
                TeamName = r.Player.TeamName,
                Position = r.Player.Position,
                Price = r.Price,
                OfferCount = r.OfferCount,
                ExpiresAt = r.ExpiresAt,
                MomentumScore = r.MomentumScore,
                LineupScore = r.LineupScore,
                FixtureScore = r.FixtureScore,
                OverallScore = r.OverallScore,
                MarketValueChangeAbs = r.MarketValueChangeAbs,
                MarketValueChangePercent = r.MarketValueChangePercent,
                DayChangeAbs = r.DayChangeAbs,
                DayChangePercent = r.DayChangePercent,
                LatestMarketValueChange = dbContext.MarketValueSnapshots
                    .Where(s => s.PlayerId == r.PlayerId)
                    .OrderByDescending(s => s.Date)
                    .Select(s => (int?)s.MarketValueChange)
                    .FirstOrDefault(),
                StartProbability = startProbabilities
                    .Where(l => l.PlayerId == r.PlayerId)
                    .Select(l => (int?)l.StartProbability)
                    .FirstOrDefault(),
                OwnerManagerName = r.SellerName,
                IsMine = r.SellerId == userId,
                OwnOfferPrice = dbContext.OwnMarketOffers
                    .Where(o => o.LeagueId == leagueId && o.UserId == userId && o.PlayerId == r.PlayerId)
                    .Select(o => (int?)o.OfferPrice)
                    .FirstOrDefault(),
                ScannedAt = r.ScannedAt,
            })
            .ToListAsync(ct);

        var forecasts = await forecastService.ForecastAsync([.. entries.Select(entry => entry.PlayerId)], ct);
        return entries.ConvertAll(entry => entry with
        {
            LastValueUpdateAt = UpdateBefore(entry.ExpiresAt, now),
            Forecast = forecasts.TryGetValue(entry.PlayerId, out var forecast) ? ForecastResponse.From(forecast) : null,
        });
    }

    private static DateTimeOffset? UpdateBefore(DateTimeOffset? expiresAt, DateTimeOffset now) =>
        expiresAt is { } end && MarketValuePredictor.LastUpdateBefore(end, GermanyTimeZone) is var update && update > now ? update : null;
}
