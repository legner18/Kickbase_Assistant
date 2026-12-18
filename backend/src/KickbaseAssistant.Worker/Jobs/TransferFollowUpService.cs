using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Market;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>Was der Abgleich nach neuen Transfers getan hat.</summary>
/// <param name="Changed">Kader oder Transfers wurden übernommen.</param>
/// <param name="AppUserInvolved">Ein App-Benutzer war beteiligt; dessen Kader pflegt OwnSquadSyncJob.</param>
public readonly record struct TransferFollowUpResult(bool Changed, bool AppUserInvolved);

/// <summary>
/// Gleich nach neuen Transfers im Activity-Feed (LiveMarketJob) Kader und Transfers der beteiligten
/// Manager nachladen, bevor die Benachrichtigung rausgeht. Sonst stünde der Spieler bis zum nächsten
/// LeagueSquadSyncJob (alle 2 Stunden) noch beim alten Manager und der Transfer bis zur nächsten
/// Liga-Analyse (alle 30 Minuten) in keiner Liste.
///
/// Je beteiligtem Manager ein Kader-Aufruf (nicht für App-Benutzer, deren Kader OwnSquadSyncJob
/// pflegt) und ein Aufruf für seine neuesten 25 Transfers. Neue Transfers kommen ohne Überzahlung
/// dazu, die trägt die nächste Liga-Analyse nach. Den geschätzten Kontostand verschiebt der Abgleich
/// um die neuen Käufe und Verkäufe, bis die Liga-Analyse ihn wieder ganz berechnet.
///
/// Der Feed nennt Manager nur beim Namen. Die Ids kommen aus der DB (App-Benutzer, Liga-Analyse,
/// Kader), nur für unbekannte Namen - neuer Manager, geänderter Name - aus dem Ranking.
/// </summary>
public class TransferFollowUpService(
    KickbaseApiClient kickbaseApiClient,
    ManagerSquadSyncService squadSync,
    LeagueDataLock dataLock,
    AppDbContext dbContext,
    ILogger<TransferFollowUpService> logger)
{
    /// <summary>So lange wird höchstens auf einen laufenden Kader-Sync oder eine Liga-Analyse gewartet.</summary>
    public static readonly TimeSpan MaxLockWait = TimeSpan.FromSeconds(60);

    /// <param name="leagueMembers">App-Benutzer der Liga.</param>
    /// <remarks>Kickbase-Aufrufe laufen über das Konto, das der Aufrufer gesetzt hat (KickbaseAccountContext).</remarks>
    public async Task<TransferFollowUpResult> ApplyAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<TransferActivity> transfers, CancellationToken ct)
    {
        var names = TransferParticipants.Names(transfers);
        if (names.Count == 0)
        {
            return default;
        }

        if (!await dataLock.WriteLock.WaitAsync(MaxLockWait, ct))
        {
            logger.LogInformation(
                "Transfer-Abgleich {LeagueName} übersprungen: Kader-Sync oder Liga-Analyse läuft seit über einer Minute.",
                league.Name);
            return default;
        }

        try
        {
            return await ApplyLockedAsync(league, leagueMembers, names, ct);
        }
        finally
        {
            dataLock.WriteLock.Release();
        }
    }

    private async Task<TransferFollowUpResult> ApplyLockedAsync(
        League league, IReadOnlyList<SyncMember> leagueMembers, IReadOnlyList<string> names, CancellationToken ct)
    {
        var managers = await FindManagersAsync(league, leagueMembers, names, ct);
        var appUserIds = leagueMembers.Select(member => member.UserId).ToHashSet();
        var squadsSynced = 0;
        var transfersAdded = 0;

        foreach (var manager in managers)
        {
            try
            {
                if (!appUserIds.Contains(manager.Id))
                {
                    await squadSync.SyncAsync(league, manager.Id, manager.Name, teamNames: null, ct);
                    squadsSynced++;
                }

                transfersAdded += await AddNewTransfersAsync(league, manager, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Transfer-Abgleich: {ManagerName} in {LeagueName} konnte nicht nachgeladen werden.", manager.Name, league.Name);
            }
        }

        await dbContext.SaveChangesAsync(ct);

        if (managers.Count > 0)
        {
            logger.LogInformation(
                "Transfer-Abgleich {LeagueName}: {SquadCount} Kader und {TransferCount} neue Transfers übernommen ({ManagerNames}).",
                league.Name, squadsSynced, transfersAdded, string.Join(", ", managers.Select(manager => manager.Name)));
        }

        return new TransferFollowUpResult(
            squadsSynced > 0 || transfersAdded > 0,
            managers.Any(manager => appUserIds.Contains(manager.Id)));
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

        var ranking = await kickbaseApiClient.GetRankingAsync(league.Id, ct);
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
