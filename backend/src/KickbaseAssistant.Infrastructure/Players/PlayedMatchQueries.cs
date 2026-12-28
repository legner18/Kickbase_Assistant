using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Players;

public static class PlayedMatchQueries
{
    /// <summary>
    /// Spieler mit Punkten in einem beendeten Spiel der laufenden Saison (Spiele früherer räumt der
    /// LiveMatchJob mit dem neuen Spielplan weg). Der Maßstab dafür, ob in den gespeicherten
    /// Spieltagspunkten (<see cref="PlayerMatchdayPerformance"/>) etwas fehlt: Wer hier steht, hat
    /// gespielt - sein Spieltag muss also Minuten haben. Wer mit 0 Punkten herausging, fehlt hier
    /// bewusst, denn 0 steht auch bei Spielern ohne Einsatz.
    /// </summary>
    public static IQueryable<LiveMatchPlayer> PlayersWithPoints(this AppDbContext dbContext) =>
        dbContext.LiveMatchPlayers.Where(player => player.Points != 0 && player.Match!.Status == LiveMatchStatus.Finished);

    /// <summary>Alle Saisons, die bei Spielern einer Liga gespeichert sind, für <see cref="LeagueSeasons.From"/>.</summary>
    public static Task<List<StoredSeason>> StoredSeasonsAsync(this AppDbContext dbContext, int competitionId, CancellationToken ct) =>
        dbContext.PlayerMatchdayPerformances
            .Where(row => row.Player!.CompetitionId == competitionId)
            .GroupBy(row => row.SeasonId)
            .Select(season => new StoredSeason(
                season.Key, season.Select(row => row.PlayerId).Distinct().Count(), season.Max(row => row.MinutesPlayed) > 0))
            .ToListAsync(ct);
}
