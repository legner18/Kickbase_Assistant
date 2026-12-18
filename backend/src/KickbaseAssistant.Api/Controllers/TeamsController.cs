using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Vereine mit Wappen und der Spielplan des Vereins eines Spielers. Nur aus der Datenbank (Teams
/// schreibt TransferMarketScanJob, LiveMatches der LiveMatchJob) - hier gibt es keinen
/// Kickbase-Aufruf.
/// </summary>
[ApiController]
[Route("api")]
public class TeamsController(AppDbContext dbContext) : ControllerBase
{
    /// <summary>Alle bekannten Vereine; imageUrl ist absolut (aus der Tabelle, sonst über die Id).</summary>
    [HttpGet("teams")]
    public async Task<ActionResult> GetTeams(CancellationToken ct)
    {
        var teams = await dbContext.Teams
            .OrderBy(t => t.Name)
            .Select(t => new { id = t.Id, competitionId = t.CompetitionId, name = t.Name, imageUrl = t.ImageUrl ?? TeamCrestUrl.ForTeam(t.Id) })
            .ToListAsync(ct);
        return Ok(teams);
    }

    /// <summary>
    /// Alle Spiele der laufenden Saison des heutigen Vereins des Spielers, je Spieltag mit Gegner,
    /// Heim/Auswärts, Ergebnis und Wappen. Die App legt das neben die Spieltagspunkte.
    /// </summary>
    [HttpGet("players/{id}/fixtures")]
    public async Task<ActionResult> GetPlayerFixtures(string id, CancellationToken ct)
    {
        var player = await dbContext.Players.FindAsync([id], ct);
        if (player is null)
        {
            return NotFound();
        }

        var competitionId = player.CompetitionId.ToString();
        var teamId = player.TeamId;
        var matches = await dbContext.LiveMatches
            .Where(m => m.CompetitionId == competitionId && (m.HomeTeamId == teamId || m.AwayTeamId == teamId))
            .OrderBy(m => m.MatchdayNumber)
            .ThenBy(m => m.KickoffAt)
            .ToListAsync(ct);

        var opponentIds = matches.Select(m => m.HomeTeamId == teamId ? m.AwayTeamId : m.HomeTeamId).Distinct().ToList();
        var teams = await dbContext.Teams
            .Where(t => opponentIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, ct);

        var fixtures = matches.Select(m =>
        {
            var isHome = m.HomeTeamId == teamId;
            var opponentId = isHome ? m.AwayTeamId : m.HomeTeamId;
            var opponent = teams.GetValueOrDefault(opponentId);
            return new
            {
                matchdayNumber = m.MatchdayNumber,
                kickoffAt = m.KickoffAt,
                status = m.Status.ToString(),
                isHome,
                opponentTeamId = opponentId,
                opponentTeamName = (isHome ? m.AwayTeamName : m.HomeTeamName) ?? opponent?.Name,
                opponentSymbol = isHome ? m.AwayTeamSymbol : m.HomeTeamSymbol,
                opponentCrestUrl = opponent?.ImageUrl ?? TeamCrestUrl.ForTeam(opponentId),
                goalsFor = isHome ? m.HomeGoals : m.AwayGoals,
                goalsAgainst = isHome ? m.AwayGoals : m.HomeGoals,
            };
        });

        return Ok(fixtures);
    }
}
