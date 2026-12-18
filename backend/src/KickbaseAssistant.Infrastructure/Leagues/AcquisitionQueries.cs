using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Leagues;

public static class AcquisitionQueries
{
    /// <summary>
    /// Transfers und Startwerte eines Managers in einer Liga, optional nur für bestimmte Spieler -
    /// Eingabe für <see cref="TransferLedger"/>.
    /// </summary>
    public static async Task<(List<LedgerTransfer> Transfers, Dictionary<string, AssignedValue> AssignedValues)> LoadLedgerInputAsync(
        this AppDbContext dbContext, string leagueId, string managerId, IReadOnlyCollection<string>? playerIds, CancellationToken ct)
    {
        var ids = playerIds?.ToArray();
        var transfers = await dbContext.LeagueTransfers
            .Where(t => t.LeagueId == leagueId && t.ManagerId == managerId && (ids == null || ids.Contains(t.PlayerId)))
            .Select(t => new LedgerTransfer(t.PlayerId, t.PlayerName, t.Type, t.Price, t.OccurredAt))
            .ToListAsync(ct);

        var assignedValues = await dbContext.AssignedPlayerValues
            .Where(a => a.LeagueId == leagueId && a.ManagerId == managerId && (ids == null || ids.Contains(a.PlayerId)))
            .ToDictionaryAsync(a => a.PlayerId, a => new AssignedValue(a.MarketValue, a.AssignedAt), ct);

        return (transfers, assignedValues);
    }

    /// <summary>
    /// Einstandswert je Kaderspieler eines Managers: der Kauf, der zum heutigen Besitz gehört,
    /// sonst der Startwert. Siehe <see cref="TransferLedger.FindAcquisitions"/>.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, Acquisition>> LoadAcquisitionsAsync(
        this AppDbContext dbContext, string leagueId, string managerId, IReadOnlyCollection<string> playerIds, CancellationToken ct)
    {
        if (playerIds.Count == 0)
        {
            return new Dictionary<string, Acquisition>();
        }

        var (transfers, assignedValues) = await dbContext.LoadLedgerInputAsync(leagueId, managerId, playerIds, ct);
        return TransferLedger.FindAcquisitions(transfers, playerIds, assignedValues);
    }
}
