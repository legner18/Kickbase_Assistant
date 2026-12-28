using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Holt die Vornamen der Spieler, die sich im Verein den Nachnamen teilen (El Mala in Köln). Kickbases
/// Listen nennen nur den Nachnamen; ohne Vornamen bekäme keiner der beiden eine Startchance. Ein Aufruf
/// je Spieler und nur, solange der Vorname fehlt - im Normalfall also keiner.
/// </summary>
public class PlayerFirstNameService(
    KickbaseApiClient kickbaseApiClient, AppDbContext dbContext, TimeProvider timeProvider, ILogger<PlayerFirstNameService> logger)
{
    /// <summary>In der ganzen Liga teilen sich nur wenige den Namen. Mehr hieße, dass etwas nicht stimmt.</summary>
    private const int MaxRequests = 20;

    /// <summary>Wer so lange nicht mehr von Kickbase kam, gehört vermutlich nicht mehr zum Verein.</summary>
    private static readonly TimeSpan SeenWithin = TimeSpan.FromDays(10);

    public async Task FillMissingAsync(CancellationToken ct)
    {
        var members = (await dbContext.SyncMembersAsync(ct)).OnePerLeague().DistinctBy(member => member.League.CompetitionId).ToList();
        foreach (var member in members)
        {
            if (int.TryParse(member.League.CompetitionId, out var competitionId))
            {
                await FillCompetitionAsync(member, competitionId, ct);
            }
        }
    }

    private async Task FillCompetitionAsync(SyncMember member, int competitionId, CancellationToken ct)
    {
        var seenSince = timeProvider.GetUtcNow() - SeenWithin;
        var players = await dbContext.Players
            .Where(player => player.CompetitionId == competitionId && player.LastSeenAt >= seenSince)
            .ToListAsync(ct);
        var missing = players
            .GroupBy(player => player.TeamId)
            .SelectMany(team => team.Where(player => player.FirstName is null && team.Any(other => other != player && ShareName(player, other))))
            .Take(MaxRequests)
            .ToList();

        using var account = KickbaseAccountContext.Use(member.UserId);
        foreach (var player in missing)
        {
            try
            {
                player.FirstName = await kickbaseApiClient.GetPlayerFirstNameAsync(member.League.Id, player.Id, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Vorname von {PlayerName} ({PlayerId}) konnte nicht geladen werden.", player.Name, player.Id);
                break;
            }

            if (player.FirstName is null)
            {
                logger.LogWarning("Kickbase nennt für {PlayerName} ({PlayerId}) keinen Vornamen.", player.Name, player.Id);
            }
        }

        await dbContext.SaveChangesAsync(ct);
    }

    private static bool ShareName(Player player, Player other) =>
        LineupPlayerMatcher.Match(player.Name, other.Name, null) != NameMatchQuality.None;
}
