using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Infrastructure.Leagues;

/// <summary>
/// Liga-Sync für einen Benutzer: legt neue Ligen an, aktualisiert bekannte und vermerkt in
/// <see cref="LeagueMember"/>, in welchen Ligen der Benutzer gerade spielt. Ligen ohne aktives
/// Mitglied werden archiviert (IsActive = false) statt gelöscht, damit ihre Historie bleibt; alle
/// Jobs filtern auf aktive Ligen und Mitgliedschaften.
///
/// Ist Kickbase:OnlyLeagueId gesetzt (nur im Worker), zählt für Admin-Konten nur diese eine Liga -
/// so bleibt die bisherige Beschränkung des Besitzers erhalten, ohne andere Benutzer auszusperren.
/// </summary>
public class LeagueSyncService(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    IOptions<KickbaseOptions> options,
    ILogger<LeagueSyncService> logger)
{
    public async Task<LeagueSyncResult> SyncAsync(string userId, CancellationToken ct)
    {
        IReadOnlyList<KickbaseLeagueDto> remoteLeagues;
        using (KickbaseAccountContext.Use(userId))
        {
            remoteLeagues = await kickbaseApiClient.GetLeaguesAsync(ct);
        }

        var onlyLeagueId = options.Value.OnlyLeagueId;
        if (!string.IsNullOrWhiteSpace(onlyLeagueId) && await dbContext.Users.AnyAsync(u => u.Id == userId && u.IsAdmin, ct))
        {
            remoteLeagues = remoteLeagues.Where(l => l.Id == onlyLeagueId).ToList();
            if (remoteLeagues.Count == 0)
            {
                logger.LogInformation("Liga-Sync: Kickbase:OnlyLeagueId {LeagueId} gehört nicht zum Konto {UserId}.", onlyLeagueId, userId);
            }
        }

        var remoteLeagueIds = remoteLeagues.Select(l => l.Id).ToHashSet();
        var memberships = await dbContext.LeagueMembers.Where(m => m.UserId == userId).ToListAsync(ct);
        var created = 0;
        var joined = 0;

        foreach (var remoteLeague in remoteLeagues)
        {
            var league = await dbContext.Leagues.FindAsync([remoteLeague.Id], ct);
            if (league is null)
            {
                dbContext.Leagues.Add(new League
                {
                    Id = remoteLeague.Id,
                    Name = remoteLeague.Name,
                    CompetitionId = remoteLeague.CompetitionId,
                });
                created++;
            }
            else
            {
                league.Name = remoteLeague.Name;
                league.CompetitionId = remoteLeague.CompetitionId;
                league.IsActive = true;
            }

            var membership = memberships.FirstOrDefault(m => m.LeagueId == remoteLeague.Id);
            if (membership is null)
            {
                dbContext.LeagueMembers.Add(new LeagueMember { LeagueId = remoteLeague.Id, UserId = userId });
                joined++;
            }
            else if (!membership.IsActive)
            {
                membership.IsActive = true;
                joined++;
            }
        }

        var left = 0;
        foreach (var membership in memberships.Where(m => m.IsActive && !remoteLeagueIds.Contains(m.LeagueId)))
        {
            membership.IsActive = false;
            left++;
        }

        await dbContext.SaveChangesAsync(ct);

        var archived = await dbContext.Leagues
            .Where(l => l.IsActive && !dbContext.LeagueMembers.Any(m => m.LeagueId == l.Id && m.IsActive))
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.IsActive, false), ct);

        return new LeagueSyncResult(created, joined, left, archived);
    }
}

public record LeagueSyncResult(int Created, int Joined, int Left, int Archived);
