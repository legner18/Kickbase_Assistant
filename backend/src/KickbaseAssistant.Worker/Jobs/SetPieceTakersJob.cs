using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Übernimmt LigaInsiders Übersicht der Standardschützen für die erwarteten Punkte, ein Abruf. Der
/// Artikel erscheint zum Saisonstart und hat jedes Jahr eine neue Adresse
/// (<see cref="LigaInsiderClient.SetPiecesPath"/>).
/// </summary>
[JobInfo("Standardschützen", "Lädt, wer bei welchem Verein Elfmeter, Ecken und Freistöße schießt (LigaInsider).")]
[DisallowConcurrentExecution]
public class SetPieceTakersJob(
    LigaInsiderClient ligaInsiderClient, AppDbContext dbContext, TimeProvider timeProvider, ILogger<SetPieceTakersJob> logger) : IJob
{
    /// <summary>Weniger Vereine heißt: Der Aufbau des Artikels hat sich geändert.</summary>
    private const int MinimumTeams = 12;

    public Task Execute(IJobExecutionContext context) => RunAsync(context.CancellationToken);

    public async Task RunAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var startYear = LeagueSeasons.StartYear(now);
        var season = $"{startYear}-{(startYear + 1) % 100:00}";
        if (!LigaInsiderClient.SetPiecesPath.Contains(season))
        {
            await dbContext.SetPieceTakers.ExecuteDeleteAsync(ct);
            logger.LogWarning(
                "Standardschützen: Die hinterlegte Übersicht gehört nicht zur Saison {Season} - bitte die neue Adresse eintragen (LigaInsiderClient.SetPiecesPath).",
                season);
            return;
        }

        var list = await ligaInsiderClient.GetSetPieceTakersAsync(ct);
        if (list.TeamCount < MinimumTeams)
        {
            logger.LogWarning(
                "Standardschützen: nur {Count} Vereine in der Übersicht gefunden - Seitenstruktur hat sich vermutlich geändert, der alte Stand bleibt.",
                list.TeamCount);
            return;
        }

        var seenSince = now - StartingChanceService.PlayerSeenWithin;
        var players = await dbContext.Players
            .Where(player => player.TeamName != null && player.LastSeenAt >= seenSince)
            .Select(player => new KickbasePlayerReference(player.Id, player.Name, player.TeamName, player.FirstName))
            .ToListAsync(ct);
        var found = new Dictionary<(string PlayerId, SetPieceKind Kind), SetPieceTaker>();
        var unmatched = new List<string>();
        foreach (var taker in list.Takers)
        {
            if (LigaInsiderPlayerResolver.ResolveInTeam(taker.PlayerName, taker.TeamName, players) is not { } playerId)
            {
                unmatched.Add($"{taker.PlayerName} ({taker.TeamName})");
                continue;
            }

            found.TryAdd((playerId, taker.Kind), new SetPieceTaker { PlayerId = playerId, Kind = taker.Kind, IsMain = taker.IsMain, UpdatedAt = now });
        }

        dbContext.SetPieceTakers.RemoveRange(await dbContext.SetPieceTakers.ToListAsync(ct));
        dbContext.SetPieceTakers.AddRange(found.Values);
        await dbContext.SaveChangesAsync(ct);

        logger.LogInformation(
            "Standardschützen: {Count} Einträge von {Teams} Vereinen gespeichert, nicht zugeordnet: {Unmatched}.",
            found.Count, list.TeamCount, unmatched.Count == 0 ? "keiner" : string.Join(", ", unmatched.Distinct()));
    }
}
