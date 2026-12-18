using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Market;

/// <summary>
/// Aktionen auf dem Transfermarkt (Phase 4): Stand eines Spielers lesen, bieten, Gebot
/// zurückziehen, anbieten, Angebot zurücknehmen, Gebote annehmen/ablehnen. Jede Aktion prüft
/// vorher gegen den frischen Live-Markt und läuft im Kickbase-Konto des Benutzers. Wird nur auf
/// ausdrückliche Aktion des Benutzers aufgerufen - kein Job schickt Gebote.
/// </summary>
public class MarketActionService(
    AppDbContext dbContext,
    KickbaseApiClient kickbaseApiClient,
    IMemoryCache cache,
    TimeProvider timeProvider,
    ILogger<MarketActionService> logger)
{
    /// <summary>Mindestabstand zwischen zwei schreibenden Kickbase-Aufrufen (Sperre bei Dauerfeuer).</summary>
    public static readonly TimeSpan WriteSpacing = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan SnapshotCacheDuration = TimeSpan.FromSeconds(20);

    private static string CacheKey(string leagueId, string userId) => $"market-snapshot:{leagueId}:{userId}";

    /// <summary>
    /// Live-Markt und Kontostand. <paramref name="allowCached"/> nur für reine Anzeigen (vorbereitete
    /// Gebote), damit nicht jede Änderung an der Liste zwei Kickbase-Abrufe kostet; Prüfungen vor
    /// dem Schreiben lesen immer frisch. Jeder frische Abruf ersetzt den Cache - nach einer Aktion
    /// liest die Antwort ohnehin neu, damit ist der Cache danach wieder aktuell.
    /// </summary>
    public async Task<MarketSnapshot> LoadSnapshotAsync(string leagueId, string userId, CancellationToken ct, bool allowCached = false)
    {
        if (allowCached && cache.TryGetValue(CacheKey(leagueId, userId), out MarketSnapshot? cached) && cached is not null)
        {
            return cached;
        }

        var ownPlayers = await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.ManagerId == userId)
            .Select(m => new { m.PlayerId, MarketValue = m.Player != null ? m.Player.MarketValue : 0 })
            .ToListAsync(ct);

        var snapshot = await CallKickbaseAsync(userId, "Transfermarkt laden", async () =>
        {
            var listings = await kickbaseApiClient.GetMarketAsync(leagueId, ct);
            var budget = await kickbaseApiClient.GetMyBudgetAsync(leagueId, ct);
            var now = timeProvider.GetUtcNow();
            return new MarketSnapshot(
                leagueId,
                userId,
                [.. listings.Select(listing => MarketListing.From(listing, now))],
                budget.Budget,
                ownPlayers.Sum(p => (double)p.MarketValue),
                ownPlayers.Select(p => p.PlayerId).ToHashSet());
        });

        cache.Set(CacheKey(leagueId, userId), snapshot, SnapshotCacheDuration);
        return snapshot;
    }

    public async Task<MarketPlayerState> GetStateAsync(string leagueId, string userId, string playerId, CancellationToken ct) =>
        await BuildStateAsync(await LoadSnapshotAsync(leagueId, userId, ct), playerId, ct);

    public async Task<MarketPlayerState> BuildStateAsync(MarketSnapshot snapshot, string playerId, CancellationToken ct)
    {
        var listing = snapshot.Find(playerId);
        var isMine = snapshot.IsMine(playerId);
        if (listing is null)
        {
            var player = await dbContext.Players.AsNoTracking().FirstOrDefaultAsync(p => p.Id == playerId, ct)
                ?? throw new MarketActionException(404, "Spieler nicht gefunden.");
            return new MarketPlayerState(
                playerId, player.Name, player.MarketValue, false, null, null, 0, isMine, null, null, [], snapshot.Budget);
        }

        return new MarketPlayerState(
            playerId,
            listing.Name,
            listing.MarketValue,
            true,
            listing.Price,
            listing.ExpiresAt,
            listing.OfferCount,
            isMine,
            listing.SellerName,
            isMine ? null : listing.MyOffer,
            isMine ? listing.Offers : [],
            snapshot.Budget);
    }

    /// <summary>Bieten oder ein vorhandenes Gebot ändern; danach der frische Stand.</summary>
    public async Task<MarketPlayerState> PlaceOfferAsync(string leagueId, string userId, string playerId, int price, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        await SendOfferAsync(snapshot, playerId, price, ct);
        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    /// <summary>
    /// Prüft ein Gebot gegen <paramref name="snapshot"/> und schickt es ab. Ein Gebot ändern heißt
    /// bei Kickbase: altes Gebot zurückziehen, dann neu bieten. Aktualisiert den Snapshot, damit
    /// mehrere Gebote nacheinander (vorbereitete Gebote) gemeinsam gegen die 33-%-Grenze zählen.
    /// </summary>
    public async Task SendOfferAsync(MarketSnapshot snapshot, string playerId, int price, CancellationToken ct)
    {
        var check = snapshot.CheckBid(playerId, price);
        if (!check.IsValid)
        {
            throw new MarketActionException(
                check.Problem is BidProblem.BelowFloor or BidProblem.NotListed ? 409 : 400, check.Message!);
        }

        var existing = snapshot.Find(playerId)!.MyOffer;
        if (existing is not null)
        {
            if (existing.Price == price)
            {
                return; // Gleiches Gebot liegt schon - nichts zu tun.
            }

            if (existing.OfferId.Length == 0)
            {
                throw new MarketActionException(502, "Kickbase hat keine Id für dein bisheriges Gebot geliefert - bitte in der Kickbase-App ändern.");
            }

            await CallKickbaseAsync(snapshot.UserId, "Gebot zurückziehen", () =>
                kickbaseApiClient.WithdrawOfferAsync(snapshot.LeagueId, playerId, existing.OfferId, ct));
            await Task.Delay(WriteSpacing, timeProvider, ct);
        }

        try
        {
            await CallKickbaseAsync(snapshot.UserId, "Bieten", () =>
                kickbaseApiClient.PlaceOfferAsync(snapshot.LeagueId, playerId, price, ct));
        }
        catch (MarketActionException ex) when (existing is not null)
        {
            throw new MarketActionException(ex.StatusCode, $"{ex.Message} Dein bisheriges Gebot ({BidValidator.FormatEuro(existing.Price)}) ist schon zurückgezogen.");
        }

        logger.LogInformation("Gebot abgegeben: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}, {Price}.", snapshot.UserId, snapshot.LeagueId, playerId, price);
        snapshot.RecordMyOffer(playerId, price);
    }

    public async Task<MarketPlayerState> WithdrawOfferAsync(string leagueId, string userId, string playerId, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        var offer = snapshot.IsMine(playerId) ? null : snapshot.Find(playerId)?.MyOffer;
        if (offer is null)
        {
            throw new MarketActionException(409, "Du hast kein offenes Gebot auf diesen Spieler.");
        }

        if (offer.OfferId.Length == 0)
        {
            throw new MarketActionException(502, "Kickbase hat keine Id für dein Gebot geliefert - bitte in der Kickbase-App zurückziehen.");
        }

        await CallKickbaseAsync(userId, "Gebot zurückziehen", () =>
            kickbaseApiClient.WithdrawOfferAsync(leagueId, playerId, offer.OfferId, ct));
        logger.LogInformation("Gebot zurückgezogen: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}.", userId, leagueId, playerId);
        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    public async Task<MarketPlayerState> ListPlayerAsync(string leagueId, string userId, string playerId, int price, CancellationToken ct)
    {
        if (price <= 0)
        {
            throw new MarketActionException(400, "Der Preis muss größer als 0 sein.");
        }

        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        if (!snapshot.OwnPlayerIds.Contains(playerId))
        {
            throw new MarketActionException(400, "Der Spieler ist nicht in deinem Kader.");
        }

        if (snapshot.Find(playerId) is not null)
        {
            throw new MarketActionException(409, "Der Spieler steht schon auf dem Transfermarkt.");
        }

        await CallKickbaseAsync(userId, "Spieler anbieten", () =>
            kickbaseApiClient.ListPlayerAsync(leagueId, playerId, price, ct));
        logger.LogInformation("Spieler angeboten: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}, {Price}.", userId, leagueId, playerId, price);
        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    public async Task<MarketPlayerState> RemoveListingAsync(string leagueId, string userId, string playerId, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        RequireOwnListing(snapshot, playerId);

        await CallKickbaseAsync(userId, "Angebot zurücknehmen", () =>
            kickbaseApiClient.RemoveListingAsync(leagueId, playerId, ct));
        logger.LogInformation("Angebot zurückgenommen: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}.", userId, leagueId, playerId);
        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    public async Task<MarketPlayerState> AcceptOfferAsync(string leagueId, string userId, string playerId, string offerId, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        var offer = RequireIncomingOffer(snapshot, playerId, offerId);

        await CallKickbaseAsync(userId, "Gebot annehmen", () =>
            kickbaseApiClient.AcceptOfferAsync(leagueId, playerId, offerId, ct));
        logger.LogInformation("Gebot angenommen: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}, {Price} von {Manager}.", userId, leagueId, playerId, offer.Price, offer.ManagerName);

        // Der Spieler ist verkauft: aus dem gespeicherten Kader nehmen, bis der Worker den Kader
        // das nächste Mal abgleicht - sonst zeigt die App ihn weiter als "mein".
        var membership = await dbContext.SquadMemberships
            .FirstOrDefaultAsync(m => m.LeagueId == leagueId && m.ManagerId == userId && m.PlayerId == playerId, ct);
        if (membership is not null)
        {
            dbContext.SquadMemberships.Remove(membership);
            await dbContext.SaveChangesAsync(ct);
        }

        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    public async Task<MarketPlayerState> DeclineOfferAsync(string leagueId, string userId, string playerId, string offerId, CancellationToken ct)
    {
        var snapshot = await LoadSnapshotAsync(leagueId, userId, ct);
        RequireIncomingOffer(snapshot, playerId, offerId);

        await CallKickbaseAsync(userId, "Gebot ablehnen", () =>
            kickbaseApiClient.DeclineOfferAsync(leagueId, playerId, offerId, ct));
        logger.LogInformation("Gebot abgelehnt: Benutzer {UserId}, Liga {LeagueId}, Spieler {PlayerId}.", userId, leagueId, playerId);
        return await GetStateAsync(leagueId, userId, playerId, ct);
    }

    private static MarketListing RequireOwnListing(MarketSnapshot snapshot, string playerId)
    {
        var listing = snapshot.Find(playerId);
        if (listing is null || !snapshot.IsMine(playerId))
        {
            throw new MarketActionException(409, "Du bietest diesen Spieler nicht auf dem Transfermarkt an.");
        }

        return listing;
    }

    private static IncomingOffer RequireIncomingOffer(MarketSnapshot snapshot, string playerId, string offerId) =>
        RequireOwnListing(snapshot, playerId).Offers.FirstOrDefault(offer => offer.OfferId == offerId)
        ?? throw new MarketActionException(409, "Dieses Gebot gibt es nicht (mehr).");

    private Task CallKickbaseAsync(string userId, string action, Func<Task> call) =>
        KickbaseCall.RunAsync(userId, action, call, logger);

    private Task<T> CallKickbaseAsync<T>(string userId, string action, Func<Task<T>> call) =>
        KickbaseCall.RunAsync(userId, action, call, logger);
}
