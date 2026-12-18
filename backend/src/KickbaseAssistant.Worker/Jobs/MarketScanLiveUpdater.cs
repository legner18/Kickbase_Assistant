using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Hält die Markt-Liste der App (MarketScanResults) zwischen zwei Transfermarkt-Scans aktuell. Läuft
/// im LiveMarketJob jede Minute mit dem ohnehin geladenen Markt der Liga: neue Angebote anderer
/// Manager oder von Kickbase kommen gleich mit Bewertung dazu, verkaufte oder zurückgezogene Spieler
/// fallen weg, bei den übrigen werden Preis, Zahl der Gebote, Ablauf und Verkäufer übernommen.
///
/// Jeder neue Spieler kostet einen Kickbase-Aufruf (Marktwerthistorie), deshalb höchstens
/// <see cref="MaxNewPlayersPerRun"/> je Lauf und Liga, der Rest folgt in den nächsten Läufen. Das
/// Restprogramm kommt aus den Daten des letzten Scans (<see cref="MarketScanState"/>), nicht aus eigenen
/// Aufrufen; fehlen sie (etwa nach einem Neustart), bleiben neue Spieler bis zum nächsten Scan weg.
/// Löschen und Aktualisieren brauchen keinen Aufruf und laufen immer. Schreibt der Scan gerade die
/// ganze Liste neu, wartet der Abgleich kurz darauf - sonst stünde ein eben verkaufter Spieler bei der
/// Benachrichtigung noch auf dem Markt. Dauert der Scan länger als <see cref="MaxScanWait"/>, setzt er
/// eine Runde aus.
/// </summary>
public class MarketScanLiveUpdater(
    MarketPlayerScorer scorer,
    MarketScanState scanState,
    AppDbContext dbContext,
    ILogger<MarketScanLiveUpdater> logger)
{
    public const int MaxNewPlayersPerRun = 10;
    public static readonly TimeSpan MaxScanWait = TimeSpan.FromSeconds(30);

    /// <param name="loadedAt">Wann der Markt geladen wurde - ab da zählen die Restlaufzeiten.</param>
    public async Task UpdateAsync(
        League league, IReadOnlyList<KickbaseMarketPlayerDto> listings, DateTimeOffset loadedAt, CancellationToken ct)
    {
        if (listings.Count == 0)
        {
            // Ein leerer Markt ist bei Kickbase eher ein Fehler als echt - dann lieber nichts löschen.
            return;
        }

        if (!await scanState.WriteLock.WaitAsync(MaxScanWait, ct))
        {
            return;
        }

        try
        {
            await UpdateRowsAsync(league, listings, loadedAt, ct);
        }
        finally
        {
            scanState.WriteLock.Release();
        }
    }

    private async Task UpdateRowsAsync(
        League league, IReadOnlyList<KickbaseMarketPlayerDto> listings, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await dbContext.MarketScanResults.Where(row => row.LeagueId == league.Id).ToListAsync(ct);
        var update = MarketScanSync.Plan(
            rows.Select(row => new MarketScanRowState(row.PlayerId, row.Price, row.OfferCount, row.ExpiresAt, row.SellerId)).ToList(),
            listings.Select(listing => new MarketListingSnapshot(
                listing.Id, listing.Name, listing.Price, listing.OfferCount, listing.EndsAt(now), listing.SellerId, listing.SellerName)).ToList(),
            MaxNewPlayersPerRun);
        if (update.IsEmpty)
        {
            return;
        }

        var gone = update.GonePlayerIds.ToHashSet();
        dbContext.MarketScanResults.RemoveRange(rows.Where(row => gone.Contains(row.PlayerId)));

        var changed = update.ChangedListings.ToDictionary(listing => listing.PlayerId);
        foreach (var row in rows)
        {
            if (changed.TryGetValue(row.PlayerId, out var listing))
            {
                row.Price = listing.Price;
                row.OfferCount = listing.OfferCount;
                row.ExpiresAt = listing.ExpiresAt;
                row.SellerId = listing.SellerId;
                row.SellerName = listing.SellerName;
            }
        }

        var added = new List<string>();
        var scoringData = update.NewListings.Count > 0 ? scanState.Get(league.Id, now) : null;
        if (scoringData is not null)
        {
            var marketPlayers = listings.DistinctBy(listing => listing.Id).ToDictionary(listing => listing.Id);
            foreach (var listing in update.NewListings)
            {
                var marketPlayer = marketPlayers[listing.PlayerId];
                await scorer.UpsertPlayerAsync(marketPlayer, league.CompetitionId, scoringData.TeamNames, ct);
                var score = await scorer.ScoreAsync(league.CompetitionId, marketPlayer.Id, marketPlayer.TeamId, scoringData, ct);
                dbContext.MarketScanResults.Add(MarketPlayerScorer.CreateResult(league.Id, marketPlayer, score, now));
                added.Add(marketPlayer.Name);
            }
        }

        await dbContext.SaveChangesAsync(ct);

        var waiting = update.DeferredCount + update.NewListings.Count - added.Count;
        if (added.Count > 0 || gone.Count > 0)
        {
            logger.LogInformation(
                "Markt-Liste {LeagueName}: {AddedCount} neu bewertet ({AddedNames}), {GoneCount} nicht mehr auf dem Markt, "
                + "{ChangedCount} aktualisiert, {WaitingCount} neue warten auf einen späteren Lauf.",
                league.Name, added.Count, added.Count == 0 ? "-" : string.Join(", ", added), gone.Count,
                update.ChangedListings.Count, waiting);
        }
        else if (waiting > 0)
        {
            logger.LogDebug(
                "Markt-Liste {LeagueName}: {WaitingCount} neue Spieler warten auf den nächsten Transfermarkt-Scan (keine Bewertungsdaten).",
                league.Name, waiting);
        }
    }
}
