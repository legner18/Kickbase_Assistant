using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Players;

/// <summary>
/// Speichert die Spieltagspunkte der Spieler (<see cref="PlayerMatchdayPerformance"/>). Daraus kommen die
/// Punkte auf der Spielerseite, Median, Startelf-Quote und die Formpunkte für Aufstellung und Traumteam.
///
/// Jeder Spieler wird für sich gespeichert: Macht einer Probleme, behalten die anderen ihre Punkte.
/// Beim ersten Mal kommen alle Saisons mit, danach nur noch die laufende - frühere ändern sich nicht mehr.
/// </summary>
public class MatchdayPointsSyncService(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<MatchdayPointsSyncService> logger)
{
    /// <summary>Ein Aufruf je Spieler - mit Pause, damit Kickbase nicht Hunderte in wenigen Sekunden abbekommt.</summary>
    private static readonly TimeSpan RequestPause = TimeSpan.FromMilliseconds(100);

    /// <summary>So oft darf Kickbase nacheinander nicht antworten, bevor der Lauf aufgibt.</summary>
    private const int MaxUnavailableInARow = 3;

    /// <summary>Scheitern so viele Spieler nacheinander, liegt es nicht an ihnen, sondern z. B. an einem geänderten Format.</summary>
    private const int MaxFailuresInARow = 10;

    /// <summary>Wer so lange in keinem Vereinskader mehr stand, hat die Liga verlassen (wie beim Traumteam).</summary>
    private static readonly TimeSpan StillInLeague = TimeSpan.FromDays(14);

    /// <summary>Nach Abpfiff zählen nur die Spiele des letzten Tages. Ältere Lücken schließt der nächtliche Lauf.</summary>
    private static readonly TimeSpan RecentMatch = TimeSpan.FromHours(24);

    /// <summary>
    /// Lädt alle Spieler aus den Kadern und vom Markt der aktiven Ligen, jeden, von dem schon Punkte
    /// gespeichert sind (ein verkaufter Spieler bliebe sonst auf dem Stand vom Verkauf stehen), und jeden,
    /// der in dieser Saison gespielt hat: Das Dreamteam wählt aus der ganzen Liga. Auch wer schon alle
    /// Spieltage hat, kommt mit - Kickbase korrigiert Punkte noch nach dem Spiel.
    /// </summary>
    public async Task SyncAllAsync(CancellationToken ct)
    {
        var players = await LoadTrackedPlayersAsync(everyoneWhoPlayed: true, ct);
        var run = new Run(players.Count);
        foreach (var player in players)
        {
            await SyncPlayerAsync(player, run, ct);
            if (run.Stopped)
            {
                break;
            }
        }

        logger.LogInformation(
            "Spieltagspunkte: {Loaded} von {Total} Spielern geladen, {New} neue Spieltage, {Doubled} doppelte zusammengeführt.",
            run.Loaded, run.Total, run.NewMatchdays, run.DoubledMatchdays);
    }

    /// <summary>
    /// Holt nach Abpfiff nur die Spieler, deren Spieltag noch leer ist. Kickbase braucht nach dem Spiel
    /// eine Weile; deshalb entscheidet je Spiel der erste Spieler, ob sich die übrigen schon lohnen.
    /// </summary>
    public async Task SyncFinishedMatchesAsync(CancellationToken ct)
    {
        var missing = await FindMissingMatchdaysAsync(ct);
        if (missing.Count == 0)
        {
            return;
        }

        var run = new Run(missing.Count);
        var waitingMatches = 0;
        foreach (var match in missing.GroupBy(entry => (entry.MatchId, entry.MatchdayNumber)))
        {
            foreach (var entry in match)
            {
                var season = await SyncPlayerAsync(entry.Player, run, ct);
                if (run.Stopped)
                {
                    break;
                }

                if (season is not null && !season.HasPlayed(match.Key.MatchdayNumber))
                {
                    waitingMatches++;
                    break;
                }
            }

            if (run.Stopped)
            {
                break;
            }
        }

        logger.LogInformation(
            "Spieltagspunkte nach Abpfiff: {Loaded} von {Total} Spielern geladen, {Waiting} Spiel(e) hat Kickbase noch nicht ausgewertet.",
            run.Loaded, run.Total, waitingMatches);
    }

    private async Task<IReadOnlyList<MissingMatchday>> FindMissingMatchdaysAsync(CancellationToken ct)
    {
        var since = timeProvider.GetUtcNow() - RecentMatch;
        var played = await dbContext.PlayersWithPoints()
            .Where(player => player.Match!.KickoffAt >= since)
            .Select(player => new { player.PlayerId, player.MatchId, player.Match!.MatchdayNumber })
            .ToListAsync(ct);
        if (played.Count == 0)
        {
            return [];
        }

        var tracked = (await LoadTrackedPlayersAsync(everyoneWhoPlayed: false, ct)).ToDictionary(player => player.Id);
        var playerIds = played.Select(entry => entry.PlayerId).Where(tracked.ContainsKey).Distinct().ToList();
        var matchdayNumbers = played.Select(entry => entry.MatchdayNumber).Distinct().ToList();

        // Derselbe Spieltag steht auch für frühere Saisons in der Tabelle, es zählt nur die laufende.
        var currentSeasons = (await dbContext.PlayerMatchdayPerformances
                .Where(row => playerIds.Contains(row.PlayerId))
                .Select(row => new { row.PlayerId, row.SeasonId })
                .Distinct()
                .ToListAsync(ct))
            .GroupBy(row => row.PlayerId)
            .ToDictionary(rows => rows.Key, rows => PlayerMatchdayPerformance.CurrentSeasonId(rows.Select(row => row.SeasonId)));
        var stored = (await dbContext.PlayerMatchdayPerformances
                .Where(row => playerIds.Contains(row.PlayerId) && matchdayNumbers.Contains(row.MatchdayNumber) && row.MinutesPlayed > 0)
                .Select(row => new { row.PlayerId, row.SeasonId, row.MatchdayNumber })
                .ToListAsync(ct))
            .Where(row => currentSeasons[row.PlayerId] == row.SeasonId)
            .Select(row => (row.PlayerId, row.MatchdayNumber))
            .ToHashSet();

        return [.. played
            .Where(entry => tracked.ContainsKey(entry.PlayerId) && !stored.Contains((entry.PlayerId, entry.MatchdayNumber)))
            .Select(entry => new MissingMatchday(tracked[entry.PlayerId], entry.MatchId, entry.MatchdayNumber))];
    }

    /// <summary>Kaderspieler zuerst, falls Kickbase mittendrin nicht mehr antwortet.</summary>
    /// <param name="everyoneWhoPlayed">
    /// Auch Spieler, die in keinem Kader und auf keinem Markt sind und von denen noch nichts gespeichert ist.
    /// Das reicht nachts; bis dahin rechnet die Punkte-Prognose mit den Punkten der Spielansicht.
    /// </param>
    private async Task<IReadOnlyList<TrackedPlayer>> LoadTrackedPlayersAsync(bool everyoneWhoPlayed, CancellationToken ct)
    {
        var leagues = await dbContext.Leagues
            .Where(league => league.IsActive)
            .Select(league => new { league.Id, league.CompetitionId })
            .ToListAsync(ct);
        var leagueIds = leagues.Select(league => league.Id).ToList();
        var competitionIds = leagues.Select(league => int.TryParse(league.CompetitionId, out var id) ? id : 0).Distinct().ToList();
        var seenSince = timeProvider.GetUtcNow() - StillInLeague;
        var played = dbContext.PlayersWithPoints();

        return await dbContext.Players
            .Where(player => player.CompetitionId > 0)
            .Select(player => new
            {
                player.Id,
                player.Name,
                player.CompetitionId,
                InSquad = dbContext.SquadMemberships.Any(m => m.PlayerId == player.Id && leagueIds.Contains(m.LeagueId)),
                OnMarket = dbContext.MarketScanResults.Any(r => r.PlayerId == player.Id && leagueIds.Contains(r.LeagueId)),
                Known = competitionIds.Contains(player.CompetitionId) && player.LastSeenAt >= seenSince
                    && (player.MatchdayPerformances.Any() || (everyoneWhoPlayed && played.Any(row => row.PlayerId == player.Id))),
            })
            .Where(player => player.InSquad || player.OnMarket || player.Known)
            .OrderByDescending(player => player.InSquad)
            .ThenBy(player => player.Id)
            .Select(player => new TrackedPlayer(player.Id, player.Name, player.CompetitionId))
            .ToListAsync(ct);
    }

    /// <summary>Lädt und speichert einen Spieler. Null, wenn das nicht ging oder Kickbase nichts über ihn hat.</summary>
    private async Task<PlayerSeason?> SyncPlayerAsync(TrackedPlayer player, Run run, CancellationToken ct)
    {
        if (run.Requests++ > 0)
        {
            await Task.Delay(RequestPause, timeProvider, ct);
        }

        try
        {
            var performance = PlayerPerformance.From(
                await kickbaseApiClient.GetPlayerPerformanceAsync(player.CompetitionId.ToString(), player.Id, ct));
            if (performance.Current is { } current)
            {
                run.NewMatchdays += await SaveAsync(player.Id, current, performance, ct);
                run.DoubledMatchdays += performance.DoubledMatchdays;
                run.Loaded++;
            }

            run.UnavailableInARow = 0;
            run.FailuresInARow = 0;
            return performance.Current;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Spieltagspunkte: {PlayerName} ({PlayerId}) konnte nicht geladen werden.", player.Name, player.Id);
            run.UnavailableInARow = KickbaseApiClient.IsUnavailable(ex) ? run.UnavailableInARow + 1 : 0;
            run.FailuresInARow++;
            if (KickbaseApiClient.IsBlockedResponse(ex) || ex is KickbaseAccountUnavailableException
                || run.UnavailableInARow >= MaxUnavailableInARow || run.FailuresInARow >= MaxFailuresInARow)
            {
                run.Stopped = true;
                logger.LogWarning(
                    "Spieltagspunkte: nach {Requests} von {Total} Spielern abgebrochen, weil es an Kickbase oder der Datenbank liegt und nicht am Spieler.",
                    run.Requests, run.Total);
            }

            return null;
        }
        finally
        {
            // Was von einem gescheiterten Spieler übrig ist, darf nicht beim nächsten mitgespeichert werden.
            dbContext.ChangeTracker.Clear();
        }
    }

    private async Task<int> SaveAsync(string playerId, PlayerSeason current, PlayerPerformance performance, CancellationToken ct)
    {
        var rows = await dbContext.PlayerMatchdayPerformances.Where(row => row.PlayerId == playerId).ToListAsync(ct);
        var rowsByMatchday = rows.ToDictionary(row => (row.SeasonId, row.MatchdayNumber));
        var newMatchdays = 0;

        foreach (var season in rows.Count == 0 ? [.. performance.Earlier, current] : new[] { current })
        {
            foreach (var matchday in season.Matchdays)
            {
                if (!rowsByMatchday.TryGetValue((season.Id, matchday.Number), out var row))
                {
                    row = new PlayerMatchdayPerformance { PlayerId = playerId, SeasonId = season.Id, MatchdayNumber = matchday.Number };
                    dbContext.PlayerMatchdayPerformances.Add(row);
                    newMatchdays++;
                }

                row.Points = matchday.Points;
                row.MinutesPlayed = matchday.MinutesPlayed;
                row.StartedInLineup = matchday.StartedInLineup;
            }
        }

        // Als laufende Saison gilt überall die höchste Nummer (PlayerMatchdayPerformance.CurrentSeasonId).
        // Die 2. Bundesliga hat eine höhere als die Bundesliga - nach einem Wechsel muss sie weichen.
        dbContext.PlayerMatchdayPerformances.RemoveRange(rows.Where(row => performance.ParallelSeasonIds.Contains(row.SeasonId)));

        await dbContext.SaveChangesAsync(ct);
        return newMatchdays;
    }

    private sealed record TrackedPlayer(string Id, string Name, int CompetitionId);

    private sealed record MissingMatchday(TrackedPlayer Player, string MatchId, int MatchdayNumber);

    private sealed class Run(int total)
    {
        public int Total => total;
        public int Requests { get; set; }
        public int Loaded { get; set; }
        public int NewMatchdays { get; set; }
        public int DoubledMatchdays { get; set; }
        public int UnavailableInARow { get; set; }
        public int FailuresInARow { get; set; }
        public bool Stopped { get; set; }
    }
}
