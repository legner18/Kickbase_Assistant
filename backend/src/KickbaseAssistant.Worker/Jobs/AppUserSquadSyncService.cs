using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Players;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Kader und Kontostand eines App-Benutzers in einer Liga aus Kickbase übernehmen, über sein eigenes
/// Konto: für OwnSquadSyncJob (alle Benutzer, alle 2 Minuten) und gleich nach einem Transfer
/// (TransferFollowUpService, nur die Beteiligten). Die Kader der übrigen Manager lädt
/// ManagerSquadSyncService.
///
/// Nur zwei leichte Aufrufe (Kader + Budget); die Bundesliga-Tabelle wird nur geladen, wenn ein
/// Spieler noch keinen Teamnamen hat (z.B. frisch gekauft und vorher nie gesehen).
///
/// Kontostand: aktualisiert nur Balance/Status/RosterGaps einer bereits vorhandenen
/// LeagueBalanceStatus-Zeile - sonst würde der Verkaufsplaner nach einem Verkauf den neuen Kader
/// mit dem alten Kontostand verrechnen. Kreditrahmen und Spieltagsinfos bleiben Sache des
/// stündlichen BalanceGuardJob (brauchen Ranking + Spielplan), der die Zeile auch anlegt.
///
/// Speichert nicht selbst - das macht der Aufrufer, der dafür LeagueDataLock.OwnSquadLock hält.
/// </summary>
public class AppUserSquadSyncService(
    KickbaseApiClient kickbaseApiClient,
    OwnSquadSyncService ownSquadSyncService,
    PlayerMetricsService playerMetricsService,
    AppDbContext dbContext,
    ILogger<AppUserSquadSyncService> logger)
{
    /// <returns>true, wenn sich Kader oder Kontostand geändert haben.</returns>
    public async Task<bool> SyncAsync(SyncMember member, CancellationToken ct)
    {
        var league = member.League;
        using var account = KickbaseAccountContext.Use(member.UserId);

        // Erst alle Kickbase-Aufrufe, dann die DB - schlägt ein Aufruf fehl, bleibt für diese Liga
        // nichts halb geändert im Change-Tracker liegen.
        var squad = await kickbaseApiClient.GetSquadAsync(league.Id, ct);
        var budget = await kickbaseApiClient.GetMyBudgetAsync(league.Id, ct);
        var teamNames = await LoadTeamNamesIfNeededAsync(league.CompetitionId, squad, ct);

        var squadChanged = await ownSquadSyncService.ApplyAsync(league, member.UserId, member.UserName, squad, teamNames, ct);

        var statusRow = await dbContext.LeagueBalanceStatuses.FirstOrDefaultAsync(s => s.LeagueId == league.Id && s.UserId == member.UserId, ct);
        var balanceChanged = statusRow is not null && statusRow.Balance != budget.Budget;
        if (statusRow is not null && (squadChanged || balanceChanged))
        {
            var positiveBuffer = await playerMetricsService.ComputePositiveMarketValueBufferAsync(squad.Select(p => p.Id), ct);
            statusRow.Balance = budget.Budget;
            statusRow.Status = BalanceGuardCalculator.GetStatus(budget.Budget, positiveBuffer);
            statusRow.RosterGaps = [.. RosterCheck.FindGaps(squad.Select(p => p.Position).ToList())];
            statusRow.UpdatedAt = DateTimeOffset.UtcNow;
        }

        return squadChanged || balanceChanged;
    }

    private async Task<IReadOnlyDictionary<string, string>> LoadTeamNamesIfNeededAsync(
        string competitionId, IReadOnlyList<KickbaseSquadPlayerDto> squad, CancellationToken ct)
    {
        var squadIds = squad.Select(p => p.Id).ToList();
        var knownTeamIds = await dbContext.Players
            .Where(p => squadIds.Contains(p.Id) && p.TeamName != null)
            .Select(p => new { p.Id, p.TeamId })
            .ToDictionaryAsync(p => p.Id, p => p.TeamId, ct);

        var needsTeamNames = squad.Any(p => !knownTeamIds.TryGetValue(p.Id, out var teamId) || teamId != p.TeamId);
        if (!needsTeamNames)
        {
            return new Dictionary<string, string>();
        }

        try
        {
            var table = await kickbaseApiClient.GetCompetitionTableAsync(competitionId, ct);
            return table.ToDictionary(t => t.Id, t => t.Name);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Kader-Sync: Tabelle für Competition {CompetitionId} konnte nicht geladen werden - Teamnamen bleiben unverändert.", competitionId);
            return new Dictionary<string, string>();
        }
    }
}
