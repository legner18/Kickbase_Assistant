using System.Globalization;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <param name="Latest">Letzter Stand als ISO-Zeit, bei <paramref name="LatestIsDate"/> nur das Datum.</param>
public record DataItem(string Key, string Label, int Count, string? Latest, bool LatestIsDate, DataState State, string? Note = null);

public record UserLeagueData(string Id, string Name, bool IsActive, IReadOnlyList<DataItem> Items);

public record UserData(
    string Id, string Name, AppUserStatus Status, string? Note, IReadOnlyList<DataItem> Items, IReadOnlyList<UserLeagueData> Leagues);

public record LeagueData(string Id, string Name, bool IsActive, IReadOnlyList<string> Members, IReadOnlyList<DataItem> Items);

public record DataOverview(
    DateTimeOffset CheckedAt, IReadOnlyList<UserData> Users, IReadOnlyList<LeagueData> Leagues, IReadOnlyList<DataItem> Shared);

/// <summary>
/// Welche Daten für wen da sind und wie alt sie sind. Getrennt nach dem, was einem Benutzer gehört
/// (Kader, Kontostand, Gebote …), was sich eine Liga teilt und was für alle gleich ist. Liest nur aus
/// der eigenen Datenbank.
/// </summary>
public class DataOverviewService(AppDbContext dbContext, TimeProvider timeProvider)
{
    public async Task<DataOverview> LoadAsync(CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var users = await dbContext.Users.AsNoTracking()
            .Select(user => new { user.Id, user.Name, user.Status, user.CredentialsRejectedAt })
            .OrderBy(user => user.Name)
            .ToListAsync(ct);
        var leagues = (await dbContext.Leagues.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(league => league.IsActive).ThenBy(league => league.Name).ToList();
        var members = await dbContext.LeagueMembers.AsNoTracking().ToListAsync(ct);

        var own = await LoadOwnDataAsync(now, ct);
        var sellAlerts = (await dbContext.SellAlerts
                .GroupBy(alert => alert.UserId)
                .Select(group => new { UserId = group.Key, Count = group.Count(), Latest = group.Max(alert => alert.CreatedAt) })
                .ToListAsync(ct))
            .ToDictionary(row => row.UserId, row => new Stand(row.Count, row.Latest));

        var userData = users.Select(user =>
        {
            var approved = user.Status == AppUserStatus.Approved;
            var memberships = leagues
                .Join(members.Where(member => member.UserId == user.Id), league => league.Id, member => member.LeagueId,
                    (league, member) => (League: league, IsActive: league.IsActive && member.IsActive))
                .ToList();
            var activeLeagues = memberships.Count(membership => membership.IsActive);
            return new UserData(
                user.Id, user.Name, user.Status, NoteFor(user.Status, user.CredentialsRejectedAt),
                [
                    new DataItem("leagues", "Aktive Ligen", activeLeagues, null, false,
                        !approved ? DataState.Info : activeLeagues == 0 ? DataState.Missing : DataState.Ok),
                    Info("sellAlerts", "Verkaufs-Alarme", sellAlerts.GetValueOrDefault(user.Id)),
                ],
                memberships.Select(membership => new UserLeagueData(
                        membership.League.Id, membership.League.Name, membership.IsActive,
                        own.ItemsFor((user.Id, membership.League.Id), expected: approved && membership.IsActive, now)))
                    .ToList());
        }).ToList();

        var loadable = users.Where(user => user.Status == AppUserStatus.Approved).Select(user => user.Id).ToHashSet();
        var names = users.ToDictionary(user => user.Id, user => user.Name);
        return new DataOverview(
            now,
            userData,
            await LoadLeagueDataAsync(leagues, members, loadable, names, now, ct),
            await LoadSharedDataAsync(now, ct));
    }

    private static string? NoteFor(AppUserStatus status, DateTimeOffset? credentialsRejectedAt) => status switch
    {
        AppUserStatus.Pending => "Wartet auf Freigabe, bis dahin wird nichts geladen.",
        AppUserStatus.Blocked => "Gesperrt, es wird nichts mehr geladen.",
        _ => credentialsRejectedAt is null ? null : "Kickbase lehnt das Passwort ab. Bis zur nächsten Anmeldung wird nichts geladen.",
    };

    private async Task<OwnData> LoadOwnDataAsync(DateTimeOffset now, CancellationToken ct)
    {
        var expectedDate = DataFreshness.ExpectedMarketValueDate(now);
        var marketValues = await (
                from membership in dbContext.SquadMemberships
                join snapshot in dbContext.MarketValueSnapshots on membership.PlayerId equals snapshot.PlayerId
                group snapshot by new { membership.ManagerId, membership.LeagueId } into squad
                select new
                {
                    squad.Key.ManagerId,
                    squad.Key.LeagueId,
                    Latest = squad.Max(snapshot => snapshot.Date),
                    Current = squad.Where(snapshot => snapshot.Date >= expectedDate).Select(snapshot => snapshot.PlayerId).Distinct().Count(),
                })
            .ToListAsync(ct);

        return new OwnData
        {
            // Mitgliedschaften haben keine eigene Zeit. Jeder Kader-Sync setzt aber bei allen Spielern
            // des Kaders LastSeenAt, der älteste davon zeigt also, wann er zuletzt durchlief.
            Squads = await PerMemberAsync(
                dbContext.SquadMemberships.Select(m => new Row { UserId = m.ManagerId, LeagueId = m.LeagueId, At = m.Player!.LastSeenAt }),
                ct, oldest: true),
            MarketValues = marketValues.ToDictionary(row => (row.ManagerId, row.LeagueId), row => (row.Current, row.Latest)),
            Balances = await PerMemberAsync(
                dbContext.LeagueBalanceStatuses.Select(s => new Row { UserId = s.UserId, LeagueId = s.LeagueId, At = s.UpdatedAt }), ct),
            Scores = await PerMemberAsync(
                dbContext.SquadPlayerScores.Select(s => new Row { UserId = s.UserId, LeagueId = s.LeagueId, At = s.ScannedAt }), ct),
            Transfers = await PerMemberAsync(
                dbContext.LeagueTransfers.Select(t => new Row { UserId = t.ManagerId, LeagueId = t.LeagueId, At = t.OccurredAt }), ct),
            Offers = await PerMemberAsync(
                dbContext.OwnMarketOffers.Select(o => new Row { UserId = o.UserId, LeagueId = o.LeagueId, At = o.UpdatedAt }), ct),
            PreparedBids = await PerMemberAsync(
                dbContext.PreparedBids.Select(b => new Row { UserId = b.UserId, LeagueId = b.LeagueId, At = b.SentAt ?? b.CreatedAt }), ct),
            DreamTeams = await PerMemberAsync(
                dbContext.DreamTeamPlans.Select(p => new Row { UserId = p.UserId, LeagueId = p.LeagueId, At = p.UpdatedAt }), ct),
            Markings = await PerMemberAsync(
                dbContext.PlayerMarkings.Select(m => new Row { UserId = m.UserId, LeagueId = m.LeagueId, At = m.CreatedAt }), ct),
            SaleLocks = await PerMemberAsync(
                dbContext.PlayerSaleLocks.Select(l => new Row { UserId = l.UserId, LeagueId = l.LeagueId, At = null }), ct),
            BalanceAlerts = await PerMemberAsync(
                dbContext.BalanceAlertsSent.Select(a => new Row { UserId = a.UserId, LeagueId = a.LeagueId, At = a.SentAt }), ct),
        };
    }

    private async Task<IReadOnlyList<LeagueData>> LoadLeagueDataAsync(
        IReadOnlyList<League> leagues, IReadOnlyList<LeagueMember> members, IReadOnlySet<string> loadable,
        IReadOnlyDictionary<string, string> userNames, DateTimeOffset now, CancellationToken ct)
    {
        var market = await PerLeagueAsync(dbContext.MarketScanResults.Select(r => new Row { LeagueId = r.LeagueId, At = r.ScannedAt }), ct);
        var transfers = await PerLeagueAsync(dbContext.LeagueTransfers.Select(t => new Row { LeagueId = t.LeagueId, At = t.OccurredAt }), ct);
        var stats = await PerLeagueAsync(dbContext.LeagueManagerStats.Select(s => new Row { LeagueId = s.LeagueId, At = s.UpdatedAt }), ct);
        var results = await PerLeagueAsync(dbContext.ManagerMatchdayResults.Select(r => new Row { LeagueId = r.LeagueId, At = r.UpdatedAt }), ct);
        var listings = await PerLeagueAsync(
            dbContext.MarketListingHistories.Select(l => new Row { LeagueId = l.LeagueId, At = l.RemovedAt ?? l.ListedAt }), ct);
        var squads = (await dbContext.SquadMemberships
                .GroupBy(m => m.LeagueId)
                .Select(group => new
                {
                    LeagueId = group.Key,
                    Players = group.Count(),
                    Managers = group.Select(m => m.ManagerId).Distinct().Count(),
                })
                .ToListAsync(ct))
            .ToDictionary(row => row.LeagueId);

        return leagues.Select(league =>
        {
            var leagueMembers = members.Where(member => member.LeagueId == league.Id).ToList();
            var expected = league.IsActive && leagueMembers.Any(member => member.IsActive && loadable.Contains(member.UserId));
            var squad = squads.GetValueOrDefault(league.Id);
            var managers = stats.GetValueOrDefault(league.Id)?.Count ?? 0;
            return new LeagueData(
                league.Id, league.Name, league.IsActive,
                leagueMembers.Where(member => userNames.ContainsKey(member.UserId)).Select(member => userNames[member.UserId]).Order().ToList(),
                [
                    Timed("marketScan", "Transfermarkt-Scan", market.GetValueOrDefault(league.Id), DataFreshness.MarketScan, expected, now),
                    Timed("managerStats", "Manager-Werte", stats.GetValueOrDefault(league.Id), DataFreshness.ManagerStats, expected, now),
                    new DataItem("squads", "Kader aller Manager", squad?.Players ?? 0, null, false,
                        !expected ? DataState.Info : squad is null || squad.Managers < managers ? DataState.Missing : DataState.Ok,
                        managers == 0 ? null : $"{squad?.Managers ?? 0} von {managers} Managern"),
                    Info("transfers", "Transfers", transfers.GetValueOrDefault(league.Id)),
                    Info("matchdayResults", "Spieltagsergebnisse", results.GetValueOrDefault(league.Id)),
                    Info("marketListings", "Marktverlauf", listings.GetValueOrDefault(league.Id)),
                ]);
        }).ToList();
    }

    private async Task<IReadOnlyList<DataItem>> LoadSharedDataAsync(DateTimeOffset now, CancellationToken ct)
    {
        var players = await dbContext.Players.CountAsync(ct);
        var snapshotCount = await dbContext.MarketValueSnapshots.CountAsync(ct);
        var snapshotDate = await dbContext.MarketValueSnapshots.MaxAsync(s => (DateOnly?)s.Date, ct);
        var snapshotPlayers = snapshotDate is null ? 0 : await dbContext.MarketValueSnapshots.CountAsync(s => s.Date == snapshotDate, ct);
        var performances = await dbContext.PlayerMatchdayPerformances.CountAsync(ct);
        var season = await dbContext.PlayerMatchdayPerformances.OrderByDescending(p => p.Id).Select(p => p.SeasonId).FirstOrDefaultAsync(ct);
        var matchday = season is null
            ? 0
            : await dbContext.PlayerMatchdayPerformances.Where(p => p.SeasonId == season).MaxAsync(p => p.MatchdayNumber, ct);
        var fixtures = await dbContext.TeamFixtures.CountAsync(ct);

        return
        [
            new DataItem("marketValues", "Marktwerte", snapshotCount, Format(snapshotDate), true,
                snapshotDate is null ? DataState.Missing
                : snapshotDate < DataFreshness.ExpectedMarketValueDate(now) ? DataState.Stale : DataState.Ok,
                snapshotDate is null ? null : $"{snapshotPlayers} Spieler am letzten Tag"),
            Timed("lineups", "Voraussichtliche Aufstellungen",
                await StandAsync(dbContext.LineupPredictions.Select(l => (DateTimeOffset?)l.ScrapedAt), ct), DataFreshness.LineupPredictions, true, now),
            Timed("news", "News",
                await StandAsync(dbContext.LigaInsiderNews.Select(n => (DateTimeOffset?)n.FirstSeenAt), ct), DataFreshness.News, true, now),
            Timed("teams", "Vereine",
                await StandAsync(dbContext.Teams.Select(t => (DateTimeOffset?)t.UpdatedAt), ct), DataFreshness.MarketScan, true, now),
            new DataItem("fixtures", "Restprogramm", fixtures, null, false, fixtures == 0 ? DataState.Missing : DataState.Ok),
            new DataItem("players", "Spieler", players, null, false, players == 0 ? DataState.Missing : DataState.Ok),
            new DataItem("performances", "Spieltagspunkte", performances, null, false, DataState.Info,
                matchday == 0 ? null : $"bis Spieltag {matchday}"),
            Info("matches", "Spiele", await StandAsync(dbContext.LiveMatches.Select(m => m.PointsUpdatedAt), ct)),
            Info("odds", "Wettquoten", await StandAsync(dbContext.MatchOdds.Select(o => (DateTimeOffset?)o.UpdatedAt), ct)),
        ];
    }

    private static async Task<Stand> StandAsync(IQueryable<DateTimeOffset?> times, CancellationToken ct) =>
        new(await times.CountAsync(ct), await times.MaxAsync(ct));

    private static async Task<Dictionary<(string UserId, string LeagueId), Stand>> PerMemberAsync(
        IQueryable<Row> rows, CancellationToken ct, bool oldest = false) =>
        (await rows
            .GroupBy(row => new { row.UserId, row.LeagueId })
            .Select(group => new
            {
                group.Key.UserId,
                group.Key.LeagueId,
                Count = group.Count(),
                Oldest = group.Min(row => row.At),
                Latest = group.Max(row => row.At),
            })
            .ToListAsync(ct))
        .ToDictionary(row => (row.UserId, row.LeagueId), row => new Stand(row.Count, oldest ? row.Oldest : row.Latest));

    private static async Task<Dictionary<string, Stand>> PerLeagueAsync(IQueryable<Row> rows, CancellationToken ct) =>
        (await rows
            .GroupBy(row => row.LeagueId)
            .Select(group => new { LeagueId = group.Key, Count = group.Count(), Latest = group.Max(row => row.At) })
            .ToListAsync(ct))
        .ToDictionary(row => row.LeagueId, row => new Stand(row.Count, row.Latest));

    private static DataItem Info(string key, string label, Stand? stand) =>
        new(key, label, stand?.Count ?? 0, Format(stand?.Latest), false, DataState.Info);

    private static DataItem Timed(string key, string label, Stand? stand, TimeSpan maxAge, bool expected, DateTimeOffset now) =>
        new(key, label, stand?.Count ?? 0, Format(stand?.Latest), false,
            expected ? DataFreshness.ByAge(stand?.Latest, maxAge, now) : DataState.Info);

    private static string? Format(DateTimeOffset? time) =>
        time?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string? Format(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed record Stand(int Count, DateTimeOffset? Latest);

    private sealed class Row
    {
        public string UserId { get; init; } = string.Empty;
        public string LeagueId { get; init; } = string.Empty;
        public DateTimeOffset? At { get; init; }
    }

    /// <summary>Alles, was einem Benutzer in einer Liga gehört, nach (Benutzer, Liga).</summary>
    private sealed class OwnData
    {
        public required Dictionary<(string, string), Stand> Squads { get; init; }
        public required Dictionary<(string, string), (int Current, DateOnly Latest)> MarketValues { get; init; }
        public required Dictionary<(string, string), Stand> Balances { get; init; }
        public required Dictionary<(string, string), Stand> Scores { get; init; }
        public required Dictionary<(string, string), Stand> Transfers { get; init; }
        public required Dictionary<(string, string), Stand> Offers { get; init; }
        public required Dictionary<(string, string), Stand> PreparedBids { get; init; }
        public required Dictionary<(string, string), Stand> DreamTeams { get; init; }
        public required Dictionary<(string, string), Stand> Markings { get; init; }
        public required Dictionary<(string, string), Stand> SaleLocks { get; init; }
        public required Dictionary<(string, string), Stand> BalanceAlerts { get; init; }

        /// <param name="expected">false bei archivierten Ligen und nicht freigegebenen Konten: dann fehlt nichts.</param>
        public IReadOnlyList<DataItem> ItemsFor((string, string) member, bool expected, DateTimeOffset now)
        {
            var squad = Squads.GetValueOrDefault(member);
            return
            [
                Timed("squad", "Kader", squad, DataFreshness.Squad, expected, now),
                MarketValueItem(member, squad?.Count ?? 0, expected),
                Timed("balance", "Kontostand", Balances.GetValueOrDefault(member), DataFreshness.Balance, expected, now),
                // Ohne Spieler im Kader gibt es auch nichts zu bewerten.
                Timed("squadScores", "Kader-Bewertung", Scores.GetValueOrDefault(member), DataFreshness.MarketScan, expected && squad is not null, now),
                Info("transfers", "Eigene Transfers", Transfers.GetValueOrDefault(member)),
                Info("offers", "Eigene Gebote", Offers.GetValueOrDefault(member)),
                Info("preparedBids", "Vorgemerkte Gebote", PreparedBids.GetValueOrDefault(member)),
                Info("dreamTeam", "Dreamteam-Plan", DreamTeams.GetValueOrDefault(member)),
                Info("markings", "Markierungen", Markings.GetValueOrDefault(member)),
                Info("saleLocks", "Verkaufssperren", SaleLocks.GetValueOrDefault(member)),
                Info("balanceAlerts", "Kontostand-Warnungen", BalanceAlerts.GetValueOrDefault(member)),
            ];
        }

        private DataItem MarketValueItem((string, string) member, int squadSize, bool expected)
        {
            var known = MarketValues.TryGetValue(member, out var values);
            var missing = squadSize - values.Current;
            return new DataItem(
                "marketValues", "Marktwerte zum Kader", values.Current, known ? Format(values.Latest) : null, true,
                !expected || squadSize == 0 ? DataState.Info
                : !known ? DataState.Missing
                : missing > 0 ? DataState.Stale : DataState.Ok,
                expected && missing > 0 ? $"{missing} von {squadSize} Spielern ohne aktuellen Wert" : null);
        }
    }
}
