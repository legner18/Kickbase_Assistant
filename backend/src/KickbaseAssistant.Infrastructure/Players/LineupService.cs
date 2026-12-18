using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Market;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Players;

/// <param name="StartProbability">Startelf-Wahrscheinlichkeit 1-5 (StartingChance), siehe StartProbabilityQueries.</param>
public record LineupPlayer(
    string PlayerId,
    string Name,
    int Position,
    string? TeamName,
    int MarketValue,
    double? AveragePoints,
    int Status,
    bool InLineup,
    int? StartProbability);

public record LineupSuggestion(string Formation, IReadOnlyList<string> PlayerIds, double ExpectedPoints);

/// <summary>Form wie Lineup der App.</summary>
public record LineupView(
    string Formation,
    IReadOnlyList<string> Formations,
    IReadOnlyList<string> LineupPlayerIds,
    IReadOnlyList<LineupPlayer> Players,
    int? Matchday,
    DateTimeOffset? LockedAt,
    bool IsLocked,
    LineupSuggestion? Suggestion);

/// <summary>
/// Eigene Aufstellung lesen und speichern (Phase 4). Die Aufstellung selbst kommt live von Kickbase,
/// Spielerdaten aus der DB, der Vorschlag vom <see cref="LineupOptimizer"/> wie im
/// Aufstellungs-Optimierer. Gespeichert wird nur auf ausdrückliche Aktion des Benutzers.
/// </summary>
public class LineupService(
    AppDbContext dbContext,
    KickbaseApiClient kickbaseApiClient,
    PlayerMetricsService playerMetricsService,
    TimeProvider timeProvider,
    ILogger<LineupService> logger)
{
    private const string DefaultFormation = "4-4-2";

    private record SquadPlayer(
        string Id, string Name, int Position, string? TeamName, int MarketValue, int AveragePoints, int StatusCode,
        string? LatestLineupStatus, int? StartProbability);

    public async Task<LineupView> GetAsync(string leagueId, string userId, CancellationToken ct)
    {
        var kickbase = await LoadKickbaseLineupAsync(leagueId, userId, ct);
        var squad = await LoadSquadAsync(leagueId, userId, ct);
        var suggestion = await SuggestAsync(squad, ct);

        var positions = squad.ToDictionary(p => p.Id, p => p.Position);
        foreach (var player in kickbase.Players.Where(p => p.Position is not null))
        {
            positions.TryAdd(player.PlayerId, player.Position!.Value);
        }

        // Torwart, Abwehr, Mittelfeld, Sturm; innerhalb der Position nach Kickbases Platz. Liefert
        // Kickbase mehr als 11 Einträge (ganzer Kader), zählen nur die mit Platz > 0.
        var entries = kickbase.Players.Count > LineupValidator.LineupSize
            ? kickbase.Players.Where(p => p.Order is > 0).ToList()
            : kickbase.Players;
        var lineupIds = entries
            .OrderBy(p => positions.GetValueOrDefault(p.PlayerId, 9))
            .ThenBy(p => p.Order ?? int.MaxValue)
            .Select(p => p.PlayerId)
            .Distinct()
            .ToList();
        var inLineup = lineupIds.ToHashSet();

        // Spieler in Kickbases Aufstellung, die im gespeicherten Kader (noch) fehlen, aus der DB ergänzen.
        var missingIds = lineupIds.Where(id => squad.All(p => p.Id != id)).ToList();
        var startProbabilities = dbContext.CurrentStartProbabilities(timeProvider.GetUtcNow());
        var extra = missingIds.Count == 0
            ? []
            : await dbContext.Players.AsNoTracking()
                .Where(p => missingIds.Contains(p.Id))
                .Select(p => new SquadPlayer(
                    p.Id, p.Name, p.Position, p.TeamName, p.MarketValue, p.AveragePoints, p.StatusCode, null,
                    startProbabilities.Where(l => l.PlayerId == p.Id).Select(l => (int?)l.StartProbability).FirstOrDefault()))
                .ToListAsync(ct);

        var players = squad.Concat(extra)
            .OrderBy(p => p.Position)
            .ThenByDescending(p => p.AveragePoints)
            .Select(p => new LineupPlayer(
                p.Id, p.Name, p.Position, p.TeamName, p.MarketValue, p.AveragePoints, p.StatusCode, inLineup.Contains(p.Id), p.StartProbability))
            .ToList();

        // Kickbases Formation so, wie sie dort steht - auch wenn sie keine der Standardformationen ist.
        var formation = (Formation.TryParse(kickbase.Formation, out var reported) ? reported.ToString() : null)
            ?? FormationFromPositions(lineupIds, positions)
            ?? suggestion?.Formation
            ?? DefaultFormation;

        var lockedAt = kickbase.LockedAt;
        return new LineupView(
            formation,
            [.. LineupOptimizer.StandardFormations.Select(f => f.ToString())],
            lineupIds,
            players,
            kickbase.Matchday,
            lockedAt,
            lockedAt is not null && timeProvider.GetUtcNow() >= lockedAt,
            suggestion);
    }

    /// <summary>Prüft und speichert die Aufstellung bei Kickbase; danach der frische Stand.</summary>
    public async Task<LineupView> SaveAsync(string leagueId, string userId, string? formation, IReadOnlyList<string>? playerIds, CancellationToken ct)
    {
        var squad = await LoadSquadAsync(leagueId, userId, ct);
        var positions = squad.ToDictionary(p => p.Id, p => p.Position);
        if (LineupValidator.Validate(formation, playerIds, positions) is { } error)
        {
            throw new MarketActionException(400, error);
        }

        var current = await LoadKickbaseLineupAsync(leagueId, userId, ct);
        if (current.LockedAt is { } lockedAt && timeProvider.GetUtcNow() >= lockedAt)
        {
            throw new MarketActionException(409, "Die Aufstellung ist für diesen Spieltag schon gesperrt.");
        }

        var ordered = LineupValidator.OrderForKickbase(playerIds!, positions);
        var normalized = LineupValidator.ParseFormation(formation)!.Value.ToString();
        await KickbaseCall.RunAsync(userId, "Aufstellung speichern", () =>
            kickbaseApiClient.SaveLineupAsync(leagueId, normalized, ordered, ct), logger);
        logger.LogInformation("Aufstellung gespeichert: Benutzer {UserId}, Liga {LeagueId}, {Formation}.", userId, leagueId, normalized);

        await Task.Delay(MarketActionService.WriteSpacing, timeProvider, ct);
        return await GetAsync(leagueId, userId, ct);
    }

    /// <summary>Erst lineup/overview; fehlt dort etwas, GET lineup. Scheitern beide, 502.</summary>
    private async Task<KickbaseLineupDto> LoadKickbaseLineupAsync(string leagueId, string userId, CancellationToken ct)
    {
        KickbaseLineupDto? overview = null;
        try
        {
            overview = await KickbaseCall.RunAsync(userId, "Aufstellung laden (overview)", () =>
                kickbaseApiClient.GetLineupOverviewAsync(leagueId, ct), logger);
            if (overview.IsComplete)
            {
                return overview;
            }
        }
        catch (MarketActionException ex) when (ex.Message != KickbaseCall.BlockedMessage)
        {
            // Rückfall unten.
        }

        var lineup = await KickbaseCall.RunAsync(userId, "Aufstellung laden", () =>
            kickbaseApiClient.GetLineupAsync(leagueId, ct), logger);
        if (overview is null)
        {
            return lineup;
        }

        return new KickbaseLineupDto(
            overview.Formation ?? lineup.Formation,
            overview.LockedAt ?? lineup.LockedAt,
            overview.Matchday ?? lineup.Matchday,
            overview.Players.Count > 0 ? overview.Players : lineup.Players);
    }

    private async Task<List<SquadPlayer>> LoadSquadAsync(string leagueId, string userId, CancellationToken ct)
    {
        var startProbabilities = dbContext.CurrentStartProbabilities(timeProvider.GetUtcNow());
        return await dbContext.SquadMemberships
            .Where(m => m.LeagueId == leagueId && m.ManagerId == userId)
            .Select(m => m.Player!)
            .Select(p => new SquadPlayer(
                p.Id,
                p.Name,
                p.Position,
                p.TeamName,
                p.MarketValue,
                p.AveragePoints,
                p.StatusCode,
                dbContext.LineupPredictions
                    .Where(l => l.PlayerId == p.Id)
                    .OrderByDescending(l => l.ScrapedAt)
                    .Select(l => (string?)l.Status.ToString())
                    .FirstOrDefault(),
                startProbabilities
                    .Where(l => l.PlayerId == p.Id)
                    .Select(l => (int?)l.StartProbability)
                    .FirstOrDefault()))
            .ToListAsync(ct);
    }

    /// <summary>Wie im Aufstellungs-Optimierer (LineupController); null, wenn keine Formation aufgeht.</summary>
    private async Task<LineupSuggestion?> SuggestAsync(IReadOnlyList<SquadPlayer> squad, CancellationToken ct)
    {
        var candidates = new List<LineupCandidate>();
        foreach (var player in squad)
        {
            var expectedPoints = await playerMetricsService.ComputeExpectedPointsAsync(player.Id, player.AveragePoints, ct);
            candidates.Add(new LineupCandidate(
                player.Id, player.Name, player.Position, expectedPoints, LineupOptimizer.StartProbability(player.LatestLineupStatus), player.StatusCode != 0));
        }

        if (LineupOptimizer.FindBestLineup(candidates) is not { } best)
        {
            return null;
        }

        var positions = candidates.ToDictionary(c => c.PlayerId, c => c.Position);
        return new LineupSuggestion(
            best.Formation.ToString(),
            LineupValidator.OrderForKickbase(best.PlayerIds, positions),
            Math.Round(best.TotalExpectedPoints, 1));
    }

    /// <summary>Formation aus den Positionen einer vollständigen Elf, wenn Kickbase keine liefert.</summary>
    private static string? FormationFromPositions(IReadOnlyList<string> lineupIds, IReadOnlyDictionary<string, int> positions)
    {
        if (lineupIds.Count != LineupValidator.LineupSize)
        {
            return null;
        }

        int Count(int position) => lineupIds.Count(id => positions.GetValueOrDefault(id) == position);
        var formation = new Formation(Count(2), Count(3), Count(4));
        return Count(1) == 1 && formation.IsComplete ? formation.ToString() : null;
    }
}
