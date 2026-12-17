using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Users;

/// <summary>Ein Benutzer in einer Liga, für den der Worker laden darf.</summary>
public record SyncMember(string UserId, string UserName, bool IsAdmin, League League);

public static class MembershipQueries
{
    /// <summary>
    /// Alle aktiven Mitgliedschaften in aktiven Ligen von Konten, für die geladen werden darf
    /// (freigegeben, Passwort nicht abgelehnt). Admins zuerst.
    /// </summary>
    public static async Task<List<SyncMember>> SyncMembersAsync(this AppDbContext dbContext, CancellationToken ct)
    {
        var rows = await (
            from member in dbContext.LeagueMembers
            join user in dbContext.Users on member.UserId equals user.Id
            join league in dbContext.Leagues on member.LeagueId equals league.Id
            where member.IsActive && league.IsActive
                && user.Status == AppUserStatus.Approved && user.CredentialsRejectedAt == null && user.EncryptedPassword != ""
            orderby user.IsAdmin descending, user.CreatedAt
            select new { user.Id, user.Name, user.IsAdmin, League = league })
            .ToListAsync(ct);
        return rows.Select(r => new SyncMember(r.Id, r.Name, r.IsAdmin, r.League)).ToList();
    }

    /// <summary>Ein Mitglied pro Liga (Admin bevorzugt): für Daten, die für die ganze Liga gelten.</summary>
    public static List<SyncMember> OnePerLeague(this IEnumerable<SyncMember> members) =>
        members.GroupBy(m => m.League.Id).Select(g => g.First()).ToList();

    /// <summary>Konten, für die geladen werden darf.</summary>
    public static IQueryable<AppUser> SyncUsers(this AppDbContext dbContext) =>
        dbContext.Users.Where(u => u.Status == AppUserStatus.Approved && u.CredentialsRejectedAt == null && u.EncryptedPassword != "");

    /// <summary>Ligen des Benutzers, auch archivierte (für das Archiv in der Web-App).</summary>
    public static IQueryable<League> LeaguesOf(this AppDbContext dbContext, string userId) =>
        dbContext.Leagues.Where(l => dbContext.LeagueMembers.Any(m => m.LeagueId == l.Id && m.UserId == userId));

    /// <summary>Die Liga, wenn der Benutzer darin spielt oder gespielt hat, sonst null.</summary>
    public static Task<League?> FindLeagueOfAsync(this AppDbContext dbContext, string userId, string leagueId, CancellationToken ct) =>
        dbContext.LeaguesOf(userId).FirstOrDefaultAsync(l => l.Id == leagueId, ct);
}
