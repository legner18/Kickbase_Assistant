using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Leagues;

public static class OwnSquadQueries
{
    /// <summary>
    /// Spieler-IDs im Kader des Benutzers - in allen seinen aktiven Ligen oder nur in der
    /// übergebenen. Quelle ist SquadMembership (ManagerId = Kickbase-User-Id des Benutzers).
    /// </summary>
    public static IQueryable<string> OwnSquadPlayerIds(this AppDbContext dbContext, string userId, string? leagueId = null) =>
        dbContext.SquadMemberships
            .Where(m => m.ManagerId == userId
                && (leagueId == null || m.LeagueId == leagueId)
                && dbContext.Leagues.Any(l => l.Id == m.LeagueId && l.IsActive)
                && dbContext.LeagueMembers.Any(lm => lm.LeagueId == m.LeagueId && lm.UserId == userId && lm.IsActive))
            .Select(m => m.PlayerId)
            .Distinct();
}

public static class SquadOwnerQueries
{
    /// <summary>
    /// Je Spieler die App-Benutzer (freigegeben, Passwort gültig), die ihn in einer aktiven Liga
    /// im Kader haben. Für Jobs, die einmal für alle laufen und dann pro Benutzer melden.
    /// </summary>
    public static async Task<Dictionary<string, HashSet<string>>> SquadOwnersByPlayerAsync(this AppDbContext dbContext, CancellationToken ct)
    {
        var rows = await (
            from membership in dbContext.SquadMemberships
            join member in dbContext.LeagueMembers on new { membership.LeagueId, UserId = membership.ManagerId } equals new { member.LeagueId, member.UserId }
            join league in dbContext.Leagues on membership.LeagueId equals league.Id
            join user in dbContext.Users on member.UserId equals user.Id
            where member.IsActive && league.IsActive
                && user.Status == Domain.Users.AppUserStatus.Approved && user.CredentialsRejectedAt == null && user.EncryptedPassword != ""
            select new { membership.PlayerId, member.UserId })
            .Distinct()
            .ToListAsync(ct);
        return rows.GroupBy(r => r.PlayerId).ToDictionary(g => g.Key, g => g.Select(r => r.UserId).ToHashSet());
    }
}
