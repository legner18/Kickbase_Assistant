using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Leagues;

public static class DepartedManagerQueries
{
    /// <summary>
    /// Nimmt Manager, die nicht mehr in der Liga sind, aus Kadern und Tabelle. Ihre Spieler sind wieder frei
    /// und kommen von Kickbase auf den Markt; ohne das gehörten sie in der App weiter ihnen. Transfers und
    /// Spieltage bleiben.
    /// </summary>
    /// <param name="managerIds">Alle, die noch in der Liga sind.</param>
    /// <returns>Zahl der gelöschten Kaderplätze.</returns>
    public static async Task<int> RemoveDepartedManagersAsync(
        this AppDbContext dbContext, string leagueId, IReadOnlyCollection<string> managerIds, CancellationToken ct)
    {
        await dbContext.LeagueManagerStats
            .Where(s => s.LeagueId == leagueId && !managerIds.Contains(s.ManagerId))
            .ExecuteDeleteAsync(ct);
        return await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && !managerIds.Contains(m.ManagerId))
            .ExecuteDeleteAsync(ct);
    }
}
