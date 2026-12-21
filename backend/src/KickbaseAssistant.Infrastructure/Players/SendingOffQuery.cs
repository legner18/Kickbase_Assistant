using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

public static class SendingOffQuery
{
    /// <summary>Platzverweise in diesen Spielen je Spiel und Spieler, aus den gespeicherten Ereignissen.</summary>
    public static async Task<IReadOnlyDictionary<(string MatchId, string PlayerId), SendingOff>> SendingOffsAsync(
        this AppDbContext dbContext, IReadOnlyCollection<string> matchIds, CancellationToken ct)
    {
        // Die Datenbank sortiert nur grob vor, damit nicht jeder Pass des Spieltags geladen wird.
        var candidates = await dbContext.LiveMatchPlayerEvents
            .Where(matchEvent => matchIds.Contains(matchEvent.Player!.MatchId)
                && matchEvent.Points <= 0
                && (EF.Functions.ILike(matchEvent.Title!, "%rot%") || EF.Functions.ILike(matchEvent.Title!, "%platzverweis%")))
            .Select(matchEvent => new { matchEvent.Player!.MatchId, matchEvent.Player.PlayerId, matchEvent.Title, matchEvent.Points })
            .ToListAsync(ct);

        return candidates
            .Select(candidate => (Key: (candidate.MatchId, candidate.PlayerId), SentOff: SendingOffs.FromEvent(candidate.Title, candidate.Points)))
            .Where(candidate => candidate.SentOff is not null)
            .GroupBy(candidate => candidate.Key)
            .ToDictionary(player => player.Key, player => player.Max(candidate => candidate.SentOff!.Value));
    }
}
