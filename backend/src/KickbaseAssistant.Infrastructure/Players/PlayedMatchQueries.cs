using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;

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
}
