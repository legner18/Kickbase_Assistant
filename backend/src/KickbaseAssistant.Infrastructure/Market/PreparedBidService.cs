using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Market;

public record PreparedBidItem(
    long Id,
    string PlayerId,
    string PlayerName,
    int Position,
    string? TeamName,
    int Price,
    int MarketValue,
    bool Listed,
    DateTimeOffset? ExpiresAt,
    PreparedBidStatus Status,
    string? Error,
    DateTimeOffset? SentAt,
    DateTimeOffset CreatedAt);

/// <summary>Form wie PreparedBids der App.</summary>
public record PreparedBidList(
    IReadOnlyList<PreparedBidItem> Items,
    BudgetInfo Budget,
    double PreparedTotal,
    double BalanceAfterAll,
    bool WithinLimit);

public record PreparedBidSendResult(long Id, bool Ok, string? Error);

public record PreparedBidSendResponse(IReadOnlyList<PreparedBidSendResult> Results, PreparedBidList Bids);

/// <summary>
/// Vorbereitete Gebote (Phase 4): in der DB gespeichert und nur auf Knopfdruck des Benutzers
/// nacheinander über <see cref="MarketActionService.SendOfferAsync"/> abgeschickt - mit denselben
/// Prüfungen wie ein einzelnes Gebot.
/// </summary>
public class PreparedBidService(
    AppDbContext dbContext,
    MarketActionService marketActions,
    TimeProvider timeProvider,
    ILogger<PreparedBidService> logger)
{
    public async Task<PreparedBidList> GetAsync(string leagueId, string userId, CancellationToken ct) =>
        await BuildAsync(leagueId, userId, await marketActions.LoadSnapshotAsync(leagueId, userId, ct, allowCached: true), ct);

    /// <summary>Legt ein Gebot an oder ersetzt den Preis eines vorhandenen für denselben Spieler.</summary>
    public async Task<PreparedBidList> SaveAsync(string leagueId, string userId, string? playerId, int price, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            throw new MarketActionException(400, "Spieler fehlt.");
        }

        RequirePositivePrice(price);
        var snapshot = await marketActions.LoadSnapshotAsync(leagueId, userId, ct, allowCached: true);
        if (snapshot.IsMine(playerId))
        {
            throw new MarketActionException(400, "Auf eigene Spieler kann man nicht bieten.");
        }

        if (snapshot.Find(playerId) is null && !await dbContext.Players.AnyAsync(p => p.Id == playerId, ct))
        {
            throw new MarketActionException(404, "Spieler nicht gefunden.");
        }

        var bid = await dbContext.PreparedBids
            .FirstOrDefaultAsync(b => b.LeagueId == leagueId && b.UserId == userId && b.PlayerId == playerId, ct);
        if (bid is null)
        {
            bid = new PreparedBid { UserId = userId, LeagueId = leagueId, PlayerId = playerId, CreatedAt = timeProvider.GetUtcNow() };
            dbContext.PreparedBids.Add(bid);
        }

        bid.ChangePrice(price);
        await dbContext.SaveChangesAsync(ct);
        return await BuildAsync(leagueId, userId, snapshot, ct);
    }

    public async Task<PreparedBidList> UpdatePriceAsync(string leagueId, string userId, long id, int price, CancellationToken ct)
    {
        RequirePositivePrice(price);
        var bid = await FindAsync(leagueId, userId, id, ct);
        bid.ChangePrice(price);
        await dbContext.SaveChangesAsync(ct);
        return await GetAsync(leagueId, userId, ct);
    }

    public async Task<PreparedBidList> DeleteAsync(string leagueId, string userId, long id, CancellationToken ct)
    {
        dbContext.PreparedBids.Remove(await FindAsync(leagueId, userId, id, ct));
        await dbContext.SaveChangesAsync(ct);
        return await GetAsync(leagueId, userId, ct);
    }

    /// <summary>
    /// Schickt die genannten Gebote (ohne <paramref name="ids"/>: alle noch vorbereiteten)
    /// nacheinander mit Abstand ab. Ein Fehler stoppt die übrigen nicht; jedes bekommt seinen Status.
    /// </summary>
    public async Task<PreparedBidSendResponse> SendAsync(string leagueId, string userId, IReadOnlyList<long>? ids, CancellationToken ct)
    {
        var query = dbContext.PreparedBids.Where(b => b.LeagueId == leagueId && b.UserId == userId);
        query = ids is null
            ? query.Where(b => b.Status == PreparedBidStatus.Prepared)
            : query.Where(b => ids.Contains(b.Id));
        var bids = await query.OrderBy(b => b.CreatedAt).ThenBy(b => b.Id).ToListAsync(ct);

        var results = new List<PreparedBidSendResult>();
        if (ids is not null)
        {
            results.AddRange(ids.Distinct()
                .Where(id => bids.All(b => b.Id != id))
                .Select(id => new PreparedBidSendResult(id, false, "Vorbereitetes Gebot nicht gefunden.")));
        }

        if (bids.Count == 0)
        {
            return new PreparedBidSendResponse(results, await GetAsync(leagueId, userId, ct));
        }

        var snapshot = await marketActions.LoadSnapshotAsync(leagueId, userId, ct);
        var first = true;
        foreach (var bid in bids)
        {
            if (bid.Status == PreparedBidStatus.Sent)
            {
                results.Add(new PreparedBidSendResult(bid.Id, false, "Schon abgeschickt."));
                continue;
            }

            if (!first)
            {
                await Task.Delay(MarketActionService.WriteSpacing, timeProvider, ct);
            }

            first = false;
            try
            {
                await marketActions.SendOfferAsync(snapshot, bid.PlayerId, bid.Price, ct);
                bid.MarkSent(timeProvider.GetUtcNow());
                results.Add(new PreparedBidSendResult(bid.Id, true, null));
            }
            catch (MarketActionException ex)
            {
                logger.LogInformation("Vorbereitetes Gebot {BidId} (Spieler {PlayerId}) nicht abgeschickt: {Error}", bid.Id, bid.PlayerId, ex.Message);
                bid.MarkFailed(ex.Message);
                results.Add(new PreparedBidSendResult(bid.Id, false, bid.Error));
            }

            // Nach jedem Gebot speichern: bricht die Anfrage ab, bleibt der Stand der schon geschickten erhalten.
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }

        var sent = bids.Where(b => b.Status == PreparedBidStatus.Sent).Select(b => b.PlayerId);
        var fresh = await marketActions.LoadAfterOffersAsync(leagueId, userId, sent, ct);
        return new PreparedBidSendResponse(results, await BuildAsync(leagueId, userId, fresh, ct));
    }

    private async Task<PreparedBidList> BuildAsync(string leagueId, string userId, MarketSnapshot snapshot, CancellationToken ct)
    {
        var bids = await dbContext.PreparedBids.AsNoTracking()
            .Where(b => b.LeagueId == leagueId && b.UserId == userId)
            .ToListAsync(ct);
        var playerIds = bids.Select(b => b.PlayerId).ToList();
        var players = await dbContext.Players.AsNoTracking()
            .Where(p => playerIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Position, p.TeamName, p.MarketValue })
            .ToDictionaryAsync(p => p.Id, ct);

        var items = bids
            .Select(bid =>
            {
                var listing = snapshot.Find(bid.PlayerId);
                var player = players.GetValueOrDefault(bid.PlayerId);
                return new PreparedBidItem(
                    bid.Id,
                    bid.PlayerId,
                    listing?.Name ?? player?.Name ?? bid.PlayerId,
                    listing?.Position ?? player?.Position ?? 0,
                    player?.TeamName,
                    bid.Price,
                    listing?.MarketValue ?? player?.MarketValue ?? 0,
                    listing is not null,
                    listing?.ExpiresAt,
                    bid.Status,
                    bid.Error,
                    bid.SentAt,
                    bid.CreatedAt);
            })
            .OrderBy(item => item.ExpiresAt ?? DateTimeOffset.MaxValue)
            .ThenBy(item => item.CreatedAt)
            .ToList();

        var budget = snapshot.Budget;
        var open = items.Where(item => item.Status != PreparedBidStatus.Sent).ToList();
        var preparedTotal = open.Sum(item => (double)item.Price);

        // Ein vorbereitetes Gebot auf einen Spieler, auf den schon ein Gebot liegt, ersetzt dieses -
        // für den Kontostand zählt nur der Unterschied.
        var replaced = open.Sum(item => (double)(snapshot.Find(item.PlayerId)?.MyOffer?.Price ?? 0));
        var balanceAfterAll = budget.BalanceAfterOffers - preparedTotal + replaced;

        return new PreparedBidList(items, budget, preparedTotal, balanceAfterAll, balanceAfterAll >= budget.Floor);
    }

    private async Task<PreparedBid> FindAsync(string leagueId, string userId, long id, CancellationToken ct) =>
        await dbContext.PreparedBids.FirstOrDefaultAsync(b => b.Id == id && b.LeagueId == leagueId && b.UserId == userId, ct)
        ?? throw new MarketActionException(404, "Vorbereitetes Gebot nicht gefunden.");

    private static void RequirePositivePrice(int price)
    {
        if (price <= 0)
        {
            throw new MarketActionException(400, "Das Gebot muss größer als 0 sein.");
        }
    }
}
