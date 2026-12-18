using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Gleich nach neuen Transfers im Activity-Feed (LiveMarketJob) Kader und Transfers der beteiligten
/// Manager nachladen, bevor die Benachrichtigung rausgeht. Sonst stünde der Spieler bis zum nächsten
/// LeagueSquadSyncJob (alle 2 Stunden) noch beim alten Manager, bei App-Benutzern bis zum nächsten
/// OwnSquadSyncJob (alle 2 Minuten), und der Transfer bis zur nächsten Liga-Analyse (alle 30 Minuten)
/// in keiner Liste.
///
/// Je beteiligtem Manager ein Kader-Aufruf (App-Benutzer: Kader und Kontostand über ihr eigenes
/// Konto) und ein Aufruf für seine neuesten 25 Transfers. Neue Transfers kommen ohne Überzahlung
/// dazu, die trägt die nächste Liga-Analyse nach. Den geschätzten Kontostand verschiebt der Abgleich
/// um die neuen Käufe und Verkäufe, bis die Liga-Analyse ihn wieder ganz berechnet.
///
/// Der Feed nennt Manager nur beim Namen. Die Ids kommen aus der DB (App-Benutzer, Liga-Analyse,
/// Kader), nur für unbekannte Namen - neuer Manager, geänderter Name - aus dem Ranking.
///
/// Jeder Schritt wird einzeln gespeichert: scheitert einer oder ist die Zeit um, bleibt das schon
/// Geladene erhalten. Den Rest holen die regelmäßigen Jobs nach.
/// </summary>
public class TransferFollowUpService(
    KickbaseApiClient kickbaseApiClient,
    AppUserSquadSyncService appUserSquadSync,
    ManagerSquadSyncService managerSquadSync,
    LeagueDataLock dataLock,
    AppDbContext dbContext,
    ILogger<TransferFollowUpService> logger)
{
    /// <summary>
    /// So lange hält der Abgleich die Benachrichtigung höchstens auf - auch wenn gerade eine
    /// Liga-Analyse oder ein Kader-Sync läuft oder Kickbase nicht antwortet.
    /// </summary>
    public static readonly TimeSpan MaxDuration = TimeSpan.FromSeconds(90);

    /// <param name="leagueMembers">App-Benutzer der Liga.</param>
    /// <returns>true, wenn Kader oder Transfers übernommen wurden.</returns>
    /// <remarks>Aufrufe für andere Manager laufen über das Konto, das der Aufrufer gesetzt hat (KickbaseAccountContext).</remarks>
    public async Task<bool> ApplyAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        var names = TransferParticipants.Names(transfers);
        if (names.Count == 0)
        {
            return false;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(MaxDuration);
        var limited = limit.Token;
        var squadsSynced = 0;
        var transfersAdded = 0;
        try
        {
            var managers = await FindManagersAsync(league, leagueMembers, names, limited);
            var appUsers = leagueMembers.Where(member => managers.Any(manager => manager.Id == member.UserId)).ToList();

            // Zuerst die App-Benutzer: um ihren Kader geht es bei "Transfer geschafft", und ihre
            // Sperre ist nie lange belegt.
            if (appUsers.Count > 0)
            {
                await LockedAsync(dataLock.OwnSquadLock, async () =>
                {
                    foreach (var user in appUsers)
                    {
                        if (await TryAndSaveAsync(league, user.UserName, () => appUserSquadSync.SyncAsync(user, limited), limited))
                        {
                            squadsSynced++;
                        }
                    }
                }, limited);
            }

            await LockedAsync(dataLock.WriteLock, async () =>
            {
                foreach (var manager in managers)
                {
                    if (appUsers.All(user => user.UserId != manager.Id)
                        && await TryAndSaveAsync(
                            league, manager.Name, () => managerSquadSync.SyncAsync(league, manager.Id, manager.Name, teamNames: null, limited), limited))
                    {
                        squadsSynced++;
                    }

                    var added = 0;
                    if (await TryAndSaveAsync(league, manager.Name, async () => added = await AddNewTransfersAsync(league, manager, limited), limited))
                    {
                        transfersAdded += added;
                    }
                }
            }, limited);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                "Transfer-Abgleich {LeagueName} nach {Seconds} Sekunden abgebrochen - den Rest holen die regelmäßigen Jobs nach.",
                league.Name, MaxDuration.TotalSeconds);
        }

        logger.LogInformation(
            "Transfer-Abgleich {LeagueName}: {SquadCount} Kader und {TransferCount} neue Transfers übernommen ({ManagerNames}).",
            league.Name, squadsSynced, transfersAdded, string.Join(", ", names));
        return squadsSynced > 0 || transfersAdded > 0;
    }

    private static async Task LockedAsync(SemaphoreSlim gate, Func<Task> action, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            await action();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Einen Schritt für einen Manager ausführen und gleich speichern. Scheitert er, wird das geloggt und
    /// sein Stand verworfen, damit nichts halb Geändertes mit dem nächsten Schritt in der DB landet.
    /// </summary>
    /// <returns>false, wenn der Schritt gescheitert ist.</returns>
    private async Task<bool> TryAndSaveAsync(League league, string managerName, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
            await dbContext.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested) // auch Timeouts des HttpClient (TaskCanceledException)
        {
            logger.LogWarning(ex, "Transfer-Abgleich: {ManagerName} in {LeagueName} konnte nicht nachgeladen werden.", managerName, league.Name);
            dbContext.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>Ids zu den Namen aus dem Feed: erst aus der DB, für Unbekannte aus dem Ranking (ein Aufruf).</summary>
    private async Task<IReadOnlyList<LeagueManagerRef>> FindManagersAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<string> names, CancellationToken ct)
    {
        var stats = await dbContext.LeagueManagerStats
            .Where(stat => stat.LeagueId == league.Id)
            .Select(stat => new { stat.ManagerId, stat.ManagerName })
            .ToListAsync(ct);
        var squadOwners = await dbContext.SquadMemberships
            .Where(membership => membership.LeagueId == league.Id)
            .Select(membership => new { membership.ManagerId, membership.ManagerName })
            .Distinct()
            .ToListAsync(ct);
        var known = leagueMembers.Select(member => new LeagueManagerRef(member.UserId, member.UserName))
            .Concat(stats.Select(stat => new LeagueManagerRef(stat.ManagerId, stat.ManagerName)))
            .Concat(squadOwners.Select(owner => new LeagueManagerRef(owner.ManagerId, owner.ManagerName)));

        var match = TransferParticipants.Match(names, known);
        if (match.Unresolved.Count == 0)
        {
            return match.Managers;
        }

        KickbaseRankingDto ranking;
        try
        {
            ranking = await kickbaseApiClient.GetRankingAsync(league.Id, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(
                ex, "Transfer-Abgleich {LeagueName}: Ranking konnte nicht geladen werden, ohne Id bleiben {ManagerNames}.",
                league.Name, string.Join(", ", match.Unresolved));
            return match.Managers;
        }

        var fromRanking = TransferParticipants.Match(
            match.Unresolved, ranking.Users.Select(user => new LeagueManagerRef(user.UserId, user.Name)));
        foreach (var name in fromRanking.Unresolved)
        {
            logger.LogWarning("Transfer-Abgleich {LeagueName}: Manager {ManagerName} steht nicht im Ranking.", league.Name, name);
        }

        return match.Managers.Concat(fromRanking.Managers).DistinctBy(manager => manager.Id).ToList();
    }

    /// <summary>Neueste Transfers des Managers holen und die noch fehlenden speichern.</summary>
    private async Task<int> AddNewTransfersAsync(League league, LeagueManagerRef manager, CancellationToken ct)
    {
        var recent = await kickbaseApiClient.GetRecentManagerTransfersAsync(league.Id, manager.Id, ct);
        if (recent.Transfers.Count == 0)
        {
            return 0;
        }

        // Eindeutig ist ein Transfer je Manager über Spieler, Richtung und Zeitpunkt (wie in der Liga-Analyse).
        var oldest = recent.Transfers.Min(transfer => transfer.OccurredAt);
        var stored = await dbContext.LeagueTransfers
            .Where(transfer => transfer.ManagerId == manager.Id && transfer.OccurredAt >= oldest)
            .Select(transfer => new { transfer.PlayerId, transfer.Type, transfer.OccurredAt })
            .ToListAsync(ct);
        var added = TransferHistorySync.FindNew(
            recent.Transfers,
            transfer => new TransferKey(transfer.PlayerId, TypeOf(transfer), transfer.OccurredAt),
            stored.Select(transfer => new TransferKey(transfer.PlayerId, transfer.Type, transfer.OccurredAt)));
        if (added.Count == 0)
        {
            return 0;
        }

        var managerName = string.IsNullOrWhiteSpace(recent.ManagerName) ? manager.Name : recent.ManagerName;
        foreach (var transfer in added)
        {
            dbContext.LeagueTransfers.Add(new LeagueTransfer
            {
                LeagueId = league.Id,
                ManagerId = manager.Id,
                ManagerName = managerName,
                PlayerId = transfer.PlayerId,
                PlayerName = transfer.PlayerName,
                Type = TypeOf(transfer),
                Price = transfer.Price,
                OtherManagerName = transfer.OtherManagerName,
                OccurredAt = transfer.OccurredAt,
            });
        }

        var stat = await dbContext.LeagueManagerStats
            .FirstOrDefaultAsync(s => s.LeagueId == league.Id && s.ManagerId == manager.Id, ct);
        if (stat is not null)
        {
            stat.EstimatedBudget += TransferHistorySync.BudgetChange(added.Select(transfer => (TypeOf(transfer), transfer.Price)));
            stat.TransferCount += added.Count;
            stat.UpdatedAt = DateTimeOffset.UtcNow;
        }

        return added.Count;
    }

    private static TransferType TypeOf(KickbaseManagerTransferDto transfer) => transfer.IsBuy ? TransferType.Buy : TransferType.Sell;
}
