using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Notifications;
using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Realtime;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Umbauplan "Echtzeit-Aktualisierung": pollt Transfermarkt-Angebote und Liga-Transfer-Aktivität
/// alle 60s und pusht nur echte Änderungen (siehe MarketChangeDetector) per SignalR, statt dem
/// Frontend volle Listen zu schicken - "nur Deltas pushen" aus dem Plan. Bewusst von
/// TransferMarketScanJob getrennt: dessen Momentum/Aufstellung/Restprogramm-Scoring braucht pro
/// Spieler mehrere Kickbase-Aufrufe (u.a. 92-Tage-Marktwert-Historie) und bleibt bei 2h, damit der
/// Account nicht durch sekündliches Scoring auffällt - dieser Job macht pro Liga nur die zwei
/// ohnehin schon vorhandenen, leichten Aufrufe (Markt + Activity-Feed).
///
/// Erster Lauf pro Liga (nach Worker-Start) seedet den Cache nur, ohne zu pushen - sonst würde
/// jedes bestehende Markt-Angebot als "neu" gemeldet.
///
/// Schreibt außerdem MarketListingHistory (Umbauplan "Zuletzt auf dem Markt") - Activities werden
/// pro Lauf nur einmal geladen und sowohl für den Live-Transfer-Push als auch für die
/// Sold/Expired-Erkennung einer verschwundenen Listung wiederverwendet (kein Extra-Aufruf).
///
/// Phase 4: aus denselben Daten kommen die Alarme OfferReceived, TransferResult und LeagueTransfer
/// (Entscheidung in MarketAlertDetector) - ohne zusätzliche Kickbase-Aufrufe.
///
/// Mit demselben Markt führt der MarketScanLiveUpdater die Markt-Liste der App nach: neue Angebote
/// mit Bewertung (ein Aufruf je neuem Spieler, höchstens 10 je Lauf und Liga), verschwundene
/// heraus. In eigenem Scope und abgefangen, damit ein Fehler dort weder Pushes noch die übrigen
/// Änderungen dieses Laufs aufhält.
///
/// Nach 22 Uhr stehen in demselben Markt auch die neuen Marktwerte: MarketValueUpdateService trägt sie ein,
/// ebenfalls ohne zusätzlichen Aufruf.
///
/// Neue Transfers lösen vor allen Transfer-Pushes den TransferFollowUpService aus: Kader und Transfers
/// der beteiligten Manager werden sofort nachgeladen, wer die Meldung antippt, sieht schon den neuen
/// Stand. Deshalb kommen die eigenen Gebote ("Transfer geschafft") erst nach Markt und Aktivitäten dran.
/// </summary>
[JobInfo("Live-Transfermarkt", "Meldet neue Angebote, Gebote und Transfers; nachts ohne Abruf.")]
[DisallowConcurrentExecution]
public class LiveMarketJob(
    KickbaseApiClient kickbaseApiClient,
    LiveHubClient liveHubClient,
    LiveMarketStateCache stateCache,
    AlertPushService alertPushService,
    LeagueDataLock dataLock,
    IServiceScopeFactory scopeFactory,
    AppDbContext dbContext,
    ILogger<LiveMarketJob> logger) : IJob
{
    private const int TransferActivityType = 15;
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        if (IsQuietNightHour(DateTimeOffset.UtcNow))
        {
            return;
        }

        // Markt und Aktivitäten sind für alle gleich: je Liga über ein Mitglied laden. Eigene
        // Gebote sieht aber nur das jeweilige Konto - dafür den Markt pro weiterem Benutzer laden.
        var members = await dbContext.SyncMembersAsync(ct);
        var pushCount = 0;

        foreach (var leagueMembers in members.GroupBy(m => m.League.Id))
        {
            var first = leagueMembers.First();
            var league = first.League;
            IReadOnlyList<TransferActivity> transfers = [];
            LoadedMarket? market = null;
            try
            {
                using var account = KickbaseAccountContext.Use(first.UserId);
                var activities = await kickbaseApiClient.GetActivitiesFeedAsync(league.Id, ct);
                transfers = activities
                    .Where(a => a.Type == TransferActivityType)
                    .Select(TryParseTransfer)
                    .OfType<TransferActivity>()
                    .ToList();

                market = await LoadMarketAsync(league.Id, ct);

                // Vor dem SignalR-Update, damit die Web-App beim Nachladen schon die neue Liste bekommt.
                await UpdateMarketScanAsync(league, market, ct);
                await UpdateMarketValuesAsync(league, market, ct);

                if (await CheckMarketAsync(league.Id, league.Name, market.Listings, transfers, ct))
                {
                    pushCount++;
                }

                if (await CheckActivityAsync(league, leagueMembers.ToList(), activities, transfers, ct))
                {
                    pushCount++;
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Live-Markt-Check: Liga {LeagueName} konnte nicht geprüft werden.", league.Name);
                // Der Abgleich ist ausgefallen: über eigene Gebote entscheidet erst der nächste Lauf.
                transfers = [];
            }

            if (market is not null)
            {
                await CheckMemberAsync(league, first, market, transfers, ct);
            }

            foreach (var other in leagueMembers.Skip(1))
            {
                await CheckMemberAsync(league, other, market: null, transfers, ct);
            }
        }

        await dbContext.SaveChangesAsync(ct);

        if (pushCount > 0)
        {
            logger.LogInformation("Live-Markt-Check: {PushCount} Update(s) gepusht.", pushCount);
        }
    }

    /// <summary>Der Markt, wie ihn ein Konto sieht. Restlaufzeiten zählen ab dem Laden, nicht ab der Auswertung.</summary>
    private sealed record LoadedMarket(IReadOnlyList<KickbaseMarketPlayerDto> Listings, DateTimeOffset LoadedAt);

    private async Task<LoadedMarket> LoadMarketAsync(string leagueId, CancellationToken ct) =>
        new(await kickbaseApiClient.GetMarketAsync(leagueId, ct), DateTimeOffset.UtcNow);

    /// <summary>Eigene Gebote eines Mitglieds prüfen; ein Fehler hält die übrigen Mitglieder nicht auf.</summary>
    /// <param name="market">Markt des Mitglieds, wenn er schon geladen ist; sonst null.</param>
    private async Task CheckMemberAsync(
        League league, SyncMember member, LoadedMarket? market, IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        try
        {
            using var account = KickbaseAccountContext.Use(member.UserId);
            await CheckOwnMarketAsync(league.Id, member, market ?? await LoadMarketAsync(league.Id, ct), transfers, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Live-Markt-Check: Gebote von {UserName} in {LeagueName} konnten nicht geprüft werden.", member.UserName, league.Name);
        }
    }

    /// <summary>
    /// Markt-Liste der App nachführen (MarketScanLiveUpdater). Eigener Scope und damit eigener
    /// DbContext: schlägt etwas fehl, bleiben Pushes und die übrigen Änderungen dieses Laufs unberührt.
    /// </summary>
    private async Task UpdateMarketScanAsync(League league, LoadedMarket market, CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<MarketScanLiveUpdater>().UpdateAsync(league, market.Listings, market.LoadedAt, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Live-Markt-Check: Markt-Liste der App für {LeagueName} konnte nicht aktualisiert werden.", league.Name);
        }
    }

    /// <summary>
    /// Neue Marktwerte nach dem 22-Uhr-Update eintragen (MarketValueUpdateService). Eigener Scope wie bei
    /// <see cref="UpdateMarketScanAsync"/>; hält gerade ein anderer Job die Sperre zu lange, klappt es beim
    /// nächsten Lauf in einer Minute.
    /// </summary>
    private async Task UpdateMarketValuesAsync(League league, LoadedMarket market, CancellationToken ct)
    {
        if (MarketValueUpdateWindow.PhaseAt(market.LoadedAt, GermanyTimeZone) == MarketValueUpdatePhase.None
            || !await dataLock.OwnSquadLock.WaitAsync(MarketScanLiveUpdater.MaxScanWait, ct))
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var marketValues = market.Listings.DistinctBy(listing => listing.Id).ToDictionary(listing => listing.Id, listing => listing.MarketValue);
            var count = await scope.ServiceProvider.GetRequiredService<MarketValueUpdateService>().ApplyAsync(marketValues, market.LoadedAt, ct);
            if (count > 0)
            {
                logger.LogInformation("Markt-Liste {LeagueName}: {Count} neue Marktwerte eingetragen.", league.Name, count);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Live-Markt-Check: Neue Marktwerte in {LeagueName} konnten nicht eingetragen werden.", league.Name);
        }
        finally
        {
            dataLock.OwnSquadLock.Release();
        }
    }

    private async Task<bool> CheckMarketAsync(
        string leagueId, string leagueName, IReadOnlyList<KickbaseMarketPlayerDto> listings,
        IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        var current = listings.ToDictionary(
            p => p.Id,
            p => new MarketListingSnapshot(p.Id, p.Name, p.Price, p.OfferCount, p.EndsAt(DateTimeOffset.UtcNow)));

        if (!stateCache.MarketByLeague.TryGetValue(leagueId, out var previous))
        {
            stateCache.MarketByLeague[leagueId] = current;
            return false;
        }

        stateCache.MarketByLeague[leagueId] = current;
        var changes = MarketChangeDetector.Detect(previous, current);

        await RecordListingHistoryAsync(leagueId, changes, transfers, ct);

        if (changes.Count == 0)
        {
            return false;
        }

        var payload = new
        {
            leagueId,
            leagueName,
            kind = "listings",
            changes = changes.Select(c => new
            {
                type = c.Type.ToString(),
                playerId = c.PlayerId,
                playerName = c.PlayerName,
                previousValue = c.PreviousValue,
                currentValue = c.CurrentValue,
            }),
        };

        await liveHubClient.PublishMarketUpdateAsync(leagueId, payload, ct);
        return true;
    }

    /// <summary>
    /// Phase 4: eigene Gebote speichern und daraus die Alarme des Mitglieds ableiten - neue Gebote
    /// anderer auf eigene Spieler (OfferReceived) und den Ausgang beendeter eigener Gebote
    /// (TransferResult). Erster Lauf je Mitglied nach dem Start merkt sich nur den Stand.
    /// </summary>
    private async Task CheckOwnMarketAsync(
        string leagueId, SyncMember member, LoadedMarket market, IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        var (listings, now) = market;
        var vanishedBids = await RecordOwnOffersAsync(leagueId, member.UserId, market, ct);
        // Vor den Pushes: lädt die App daraufhin neu, soll das beendete Gebot schon weg sein.
        await dbContext.SaveChangesAsync(ct);
        var key = LiveMarketStateCache.Key(leagueId, member.UserId);

        var offers = ReceivedOffers(listings, member.UserId);
        var hadOffers = stateCache.ReceivedOfferKeysByMember.TryGetValue(key, out var previousOfferKeys);
        stateCache.ReceivedOfferKeysByMember[key] = offers.Select(offer => offer.OfferKey).ToHashSet();
        if (hadOffers)
        {
            foreach (var offer in MarketAlertDetector.NewOffers(previousOfferKeys!, offers))
            {
                await PushAsync(member.UserId, AlertKind.OfferReceived, MarketAlertTexts.OfferReceived(offer), "moneybag", $"spieler/{offer.PlayerId}", ct);
            }
        }

        if (!stateCache.PendingResultsByMember.TryGetValue(key, out var pending))
        {
            stateCache.PendingResultsByMember[key] = [];
            return;
        }

        var listedPlayerIds = listings.Select(listing => listing.Id).ToHashSet();
        var ownBidPlayerIds = listings.Where(listing => listing.UserOfferPrice is > 0).Select(listing => listing.Id).ToHashSet();
        pending.AddRange(MarketAlertDetector.EndedBids(vanishedBids, ownBidPlayerIds, listedPlayerIds, now)
            .Select(bid => new PendingTransferResult(bid, now)));
        if (pending.Count == 0)
        {
            return;
        }

        var pendingPlayerIds = pending.Select(result => result.Bid.PlayerId).ToList();
        var inSquad = (await dbContext.SquadMemberships
                .Where(s => s.LeagueId == leagueId && s.ManagerId == member.UserId && pendingPlayerIds.Contains(s.PlayerId))
                .Select(s => s.PlayerId)
                .ToListAsync(ct))
            .ToHashSet();

        foreach (var result in pending.ToList())
        {
            var decision = MarketAlertDetector.DecideTransferResult(result, member.UserName, transfers, inSquad.Contains(result.Bid.PlayerId), now);
            if (decision is null)
            {
                continue;
            }

            pending.Remove(result);
            var won = decision.Value.Outcome == TransferOutcome.Won;
            await PushAsync(
                member.UserId, AlertKind.TransferResult, MarketAlertTexts.TransferResult(result.Bid, decision.Value),
                won ? "tada" : "see_no_evil", $"spieler/{result.Bid.PlayerId}", ct);
        }
    }

    /// <summary>
    /// Gebote anderer Manager stehen nur bei eigenen Angeboten im Markt ("ofs"). Gebote ohne
    /// Manager-Id (vermutlich das Angebot von Kickbase selbst) zählen nicht.
    /// </summary>
    private static List<ReceivedOffer> ReceivedOffers(IReadOnlyList<KickbaseMarketPlayerDto> listings, string userId) =>
        listings
            .Where(listing => listing.Offers is { Count: > 0 } && (listing.Seller?.Id is null || listing.Seller.Id == userId))
            .SelectMany(listing => listing.Offers!
                .Where(offer => !string.IsNullOrEmpty(offer.UserId) && offer.UserId != "0" && offer.UserId != userId && offer.Price > 0)
                .Select(offer => new ReceivedOffer(
                    $"{listing.Id}:{offer.OfferId ?? $"{offer.UserId}:{offer.Price}"}",
                    listing.Id,
                    listing.Name,
                    string.IsNullOrWhiteSpace(offer.UserName) ? "Ein Manager" : offer.UserName,
                    offer.Price,
                    listing.MarketValue)))
            .ToList();

    /// <summary>Ein Fehler beim Versand soll die übrigen Prüfungen des Laufs nicht abbrechen.</summary>
    private async Task PushAsync(string userId, AlertKind kind, AlertText text, string tags, string route, CancellationToken ct)
    {
        try
        {
            await alertPushService.SendAsync(userId, kind, text.Title, text.Message, tags, route, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Live-Markt-Check: Push {Kind} an {UserId} fehlgeschlagen.", kind, userId);
        }
    }

    /// <returns>Eigene Gebote, die seit dem letzten Lauf verschwunden sind.</returns>
    private async Task<List<OwnBid>> RecordOwnOffersAsync(string leagueId, string userId, LoadedMarket market, CancellationToken ct)
    {
        var (listings, now) = market;
        var ownOffers = listings
            .Where(listing => listing.UserOfferPrice is > 0)
            .ToDictionary(listing => listing.Id);

        var existing = await dbContext.OwnMarketOffers
            .Where(offer => offer.LeagueId == leagueId && offer.UserId == userId)
            .ToListAsync(ct);

        var vanished = existing.Where(offer => !ownOffers.ContainsKey(offer.PlayerId)).ToList();
        dbContext.OwnMarketOffers.RemoveRange(vanished);

        var existingByPlayerId = existing.ToDictionary(offer => offer.PlayerId);

        foreach (var listing in ownOffers.Values)
        {
            if (!existingByPlayerId.TryGetValue(listing.Id, out var offer))
            {
                offer = new OwnMarketOffer { UserId = userId, LeagueId = leagueId, PlayerId = listing.Id, PlayerName = listing.Name };
                dbContext.OwnMarketOffers.Add(offer);
            }

            var offerPrice = listing.UserOfferPrice!.Value;
            var expiresAt = listing.EndsAt(now);
            var hasChanged = offer.Id == 0
                || offer.OfferPrice != offerPrice
                || offer.MarketValue != listing.MarketValue
                || offer.ListingPrice != listing.Price
                || MarketScanSync.ExpiryMoved(offer.ExpiresAt, expiresAt);
            if (!hasChanged)
            {
                continue;
            }

            offer.PlayerName = listing.Name;
            offer.OfferPrice = offerPrice;
            offer.MarketValue = listing.MarketValue;
            offer.ListingPrice = listing.Price;
            offer.ExpiresAt = expiresAt;
            offer.UpdatedAt = now;
        }

        return vanished
            .Select(offer => new OwnBid(offer.PlayerId, offer.PlayerName, offer.OfferPrice, offer.MarketValue, offer.ExpiresAt, offer.UpdatedAt))
            .ToList();
    }

    /// <summary>
    /// New -> öffnet einen MarketListingHistory-Eintrag. Removed -> schließt den offenen Eintrag
    /// für diesen Spieler; Sold, wenn im selben Lauf eine passende Transfer-Activity für denselben
    /// Spieler gefunden wurde, sonst Expired (Best-Effort, siehe MarketListingHistory-Doku).
    /// </summary>
    private async Task RecordListingHistoryAsync(
        string leagueId, IReadOnlyList<MarketChange> changes, IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        foreach (var change in changes)
        {
            if (change.Type == MarketChangeType.New)
            {
                dbContext.MarketListingHistories.Add(new MarketListingHistory
                {
                    LeagueId = leagueId,
                    PlayerId = change.PlayerId,
                    PlayerName = change.PlayerName,
                    ListedAt = DateTimeOffset.UtcNow,
                    Price = change.CurrentValue ?? 0,
                    Outcome = MarketListingOutcome.Open,
                });
            }
            else if (change.Type == MarketChangeType.Removed)
            {
                var open = await dbContext.MarketListingHistories
                    .Where(h => h.LeagueId == leagueId && h.PlayerId == change.PlayerId && h.Outcome == MarketListingOutcome.Open)
                    .OrderByDescending(h => h.ListedAt)
                    .FirstOrDefaultAsync(ct);
                if (open is null)
                {
                    continue; // Listung existierte schon vor dem ersten Worker-Start nach diesem Feature.
                }

                open.RemovedAt = DateTimeOffset.UtcNow;
                open.Outcome = transfers.Any(t => t.PlayerId == change.PlayerId)
                    ? MarketListingOutcome.Sold
                    : MarketListingOutcome.Expired;
            }
        }
    }

    private async Task<bool> CheckActivityAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<KickbaseActivityItemDto> activities,
        IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        var leagueId = league.Id;
        var leagueName = league.Name;
        if (activities.Count == 0)
        {
            return false;
        }

        var latestSeen = activities.Max(a => a.OccurredAt);

        if (!stateCache.LastActivitySeenByLeague.TryGetValue(leagueId, out var lastSeen))
        {
            stateCache.LastActivitySeenByLeague[leagueId] = latestSeen;
            return false;
        }

        var newTransfers = transfers.Where(t => t.OccurredAt > lastSeen).OrderBy(t => t.OccurredAt).ToList();
        stateCache.LastActivitySeenByLeague[leagueId] = latestSeen;

        if (newTransfers.Count == 0)
        {
            return false;
        }

        await FollowUpTransfersAsync(league, leagueMembers, newTransfers, ct);

        var payload = new
        {
            leagueId,
            leagueName,
            kind = "transfers",
            transfers = newTransfers.Select(t => new
            {
                occurredAt = t.OccurredAt,
                playerName = t.PlayerName,
                price = t.Price,
                managerName = t.BuyerName ?? t.SellerName,
                type = t.BuyerName is not null ? "Buy" : "Sell",
            }),
        };

        await liveHubClient.PublishMarketUpdateAsync(leagueId, payload, ct);

        // Phase 4: ein Push je Lauf und Mitglied mit allen neuen Transfers der anderen, statt einem pro Transfer.
        foreach (var member in leagueMembers)
        {
            var others = MarketAlertDetector.TransfersOfOthers(newTransfers, member.UserName);
            if (others.Count > 0)
            {
                var route = others.Count == 1 ? $"spieler/{others[0].PlayerId}" : "liga-analyse";
                await PushAsync(member.UserId, AlertKind.LeagueTransfer, MarketAlertTexts.LeagueTransfers(leagueName, others), "handshake", route, ct);
            }
        }

        return true;
    }

    /// <summary>
    /// Kader und Transfers der beteiligten Manager nachladen (TransferFollowUpService), bevor die
    /// Pushes rausgehen. Eigener Scope und abgefangen: ein Fehler hier hält die Meldungen nicht auf.
    /// </summary>
    private async Task FollowUpTransfersAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<TransferActivity> newTransfers, CancellationToken ct)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var changed = await scope.ServiceProvider.GetRequiredService<TransferFollowUpService>()
                .ApplyAsync(league, leagueMembers, newTransfers, ct);
            if (changed)
            {
                await liveHubClient.PublishSquadUpdateAsync(league.Id, ct);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Live-Markt-Check: Kader nach neuen Transfers in {LeagueName} konnten nicht nachgeladen werden.", league.Name);
        }
    }

    /// <summary>
    /// "data" trägt je nach Transfer-Richtung "byr" (Käufer, inneres "t"=1) und/oder "slr"
    /// (Verkäufer, inneres "t"=2) - siehe KickbaseActivityItemDto. Alles andere (z.B. zugeloste
    /// Spieler ohne byr/slr) wird übersprungen statt geraten.
    /// </summary>
    private static TransferActivity? TryParseTransfer(KickbaseActivityItemDto activity)
    {
        var data = activity.Data;
        if (!data.TryGetProperty("pi", out var playerIdEl)
            || !data.TryGetProperty("pn", out var playerNameEl)
            || !data.TryGetProperty("trp", out var priceEl))
        {
            return null;
        }

        var hasBuyer = data.TryGetProperty("byr", out var buyerEl);
        var hasSeller = data.TryGetProperty("slr", out var sellerEl);
        if (!hasBuyer && !hasSeller)
        {
            return null;
        }

        return new TransferActivity(
            playerIdEl.GetString() ?? "",
            playerNameEl.GetString() ?? "",
            activity.OccurredAt,
            priceEl.GetInt64(),
            hasBuyer ? buyerEl.GetString() ?? "" : null,
            hasSeller ? sellerEl.GetString() : null);
    }

    private static bool IsQuietNightHour(DateTimeOffset utcNow)
    {
        var hour = TimeZoneInfo.ConvertTime(utcNow, GermanyTimeZone).Hour;
        return hour is >= 1 and < 7;
    }
}
