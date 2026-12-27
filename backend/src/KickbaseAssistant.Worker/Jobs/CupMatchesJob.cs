using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Cups;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Spiele der Bundesligisten in DFB-Pokal und Europapokal, für die Belastung unter der Woche in den
/// erwarteten Punkten. Höchstens acht Abrufe bei OpenLigaDB. Fällt ein Wettbewerb aus, bleiben seine
/// gespeicherten Spiele stehen.
/// </summary>
[JobInfo("Pokal und Europapokal", "Lädt die Termine der Bundesligisten in DFB-Pokal und Europapokal (OpenLigaDB).")]
[DisallowConcurrentExecution]
public class CupMatchesJob(
    OpenLigaClient openLigaClient, AppDbContext dbContext, TimeProvider timeProvider, ILogger<CupMatchesJob> logger) : IJob
{
    private const string BundesligaId = "1";

    private static readonly (string Shortcut, string Name)[] Competitions =
    [
        ("dfb", "DFB-Pokal"), ("ucl", "Champions League"), ("uel", "Europa League"), ("uecl", "Conference League"),
    ];

    public Task Execute(IJobExecutionContext context) => RunAsync(context.CancellationToken);

    public async Task RunAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var teams = await dbContext.Teams.Where(team => team.CompetitionId == BundesligaId).ToListAsync(ct);
        var teamsByOpenLigaId = teams
            .Where(team => OpenLigaTeamMap.TeamId(team.Name) is not null)
            .ToDictionary(team => OpenLigaTeamMap.TeamId(team.Name)!.Value, team => team.Id);
        var seasonStart = LeagueSeasons.StartOf(now);
        if (teams.Where(team => team.UpdatedAt >= seasonStart && OpenLigaTeamMap.TeamId(team.Name) is null).ToList() is { Count: > 0 } unknown)
        {
            logger.LogWarning(
                "Pokalspiele: keine OpenLigaDB-Id für {Teams} hinterlegt (OpenLigaTeamMap).", string.Join(", ", unknown.Select(team => team.Name)));
        }

        var saved = 0;
        foreach (var (shortcut, name) in Competitions)
        {
            IReadOnlyList<OpenLigaMatch> matches;
            try
            {
                matches = await openLigaClient.GetMatchesAsync(shortcut, LeagueSeasons.StartYear(now), ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Pokalspiele: {Competition} konnte nicht geladen werden.", name);
                continue;
            }

            var rows = matches
                .SelectMany(match => new[] { (Match: match, Team: match.Team1, Opponent: match.Team2), (Match: match, Team: match.Team2, Opponent: match.Team1) })
                .Where(side => side.Team is not null && teamsByOpenLigaId.ContainsKey(side.Team.TeamId))
                .Select(side => new CupMatch
                {
                    TeamId = teamsByOpenLigaId[side.Team!.TeamId],
                    Competition = name,
                    OpponentName = side.Opponent?.TeamName ?? "offen",
                    KickoffAt = side.Match.MatchDateTimeUTC.ToUniversalTime(),
                    UpdatedAt = now,
                })
                .DistinctBy(row => (row.TeamId, row.KickoffAt))
                .ToList();

            dbContext.CupMatches.RemoveRange(await dbContext.CupMatches.Where(match => match.Competition == name).ToListAsync(ct));
            dbContext.CupMatches.AddRange(rows);
            await dbContext.SaveChangesAsync(ct);
            saved += rows.Count;
        }

        logger.LogInformation("Pokalspiele: {Count} Spiele der Bundesligisten gespeichert.", saved);
    }
}
