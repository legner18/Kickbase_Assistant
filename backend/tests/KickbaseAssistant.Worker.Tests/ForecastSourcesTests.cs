using KickbaseAssistant.Api.Tests;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Cups;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.LigaInsider;
using KickbaseAssistant.Infrastructure.Odds;
using KickbaseAssistant.Worker.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Worker.Tests;

/// <summary>Jobs, die Quellen für die erwarteten Punkte laden: Standardschützen, Pokalspiele und Wettquoten.</summary>
public class ForecastSourcesTests(WorkerDatabase database) : IClassFixture<WorkerDatabase>, IAsyncLifetime
{
    private static readonly DateTimeOffset InSeason = new(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);

    private readonly StubKickbase _web = new();
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        if (WorkerDatabase.SkipReason is not null)
        {
            return;
        }

        _db = database.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task SetPieceTakers_AreReplacedByTheNewList()
    {
        foreach (var (name, id) in Teams)
        {
            _db.Players.Add(new Player { Id = $"m{id}", Name = "Muster", TeamId = id, TeamName = name, Position = 3, LastSeenAt = InSeason });
        }

        _db.Players.Add(new Player { Id = "alt", Name = "Alt", TeamId = "1", TeamName = "Bayern", Position = 3, LastSeenAt = InSeason });
        _db.SetPieceTakers.Add(new SetPieceTaker { PlayerId = "alt", Kind = SetPieceKind.Penalty });
        _db.SetPieceTakers.Add(new SetPieceTaker { PlayerId = "m1", Kind = SetPieceKind.Penalty });
        await _db.SaveChangesAsync();

        // Zu wenige Vereine: Der alte Stand bleibt.
        _web.Answers[LigaInsiderClient.SetPiecesPath] = Article(3);
        await SetPieceTakers(InSeason);
        Assert.Equal(["alt", "m1"], await StoredTakersAsync());

        _web.Answers[LigaInsiderClient.SetPiecesPath] = Article(18);
        await SetPieceTakers(InSeason);
        Assert.Equal(Teams.Select(team => $"m{team.Id}").Order(), await StoredTakersAsync());
        Assert.True((await _db.SetPieceTakers.SingleAsync(taker => taker.PlayerId == "m1")).IsMain);
    }

    /// <summary>In der nächsten Saison gilt die hinterlegte Übersicht nicht mehr.</summary>
    [DatabaseFact]
    public async Task SetPieceTakers_OfAnOldSeasonAreDropped()
    {
        _db.Players.Add(new Player { Id = "alt", Name = "Alt", TeamId = "1", TeamName = "Bayern", Position = 3, LastSeenAt = InSeason });
        _db.SetPieceTakers.Add(new SetPieceTaker { PlayerId = "alt", Kind = SetPieceKind.Penalty });
        await _db.SaveChangesAsync();

        await SetPieceTakers(InSeason.AddYears(1));

        Assert.Empty(await StoredTakersAsync());
        Assert.Empty(_web.Reads);
    }

    [DatabaseFact]
    public async Task CupMatches_KeepOnlyBundesligaTeams()
    {
        _db.Teams.AddRange(
            new Team { Id = "k-koeln", Name = "Köln", CompetitionId = "1", UpdatedAt = InSeason },
            new Team { Id = "k-freiburg", Name = "Freiburg", CompetitionId = "1", UpdatedAt = InSeason });
        _db.CupMatches.Add(new CupMatch { TeamId = "k-koeln", Competition = "DFB-Pokal", OpponentName = "alt", KickoffAt = InSeason });
        _db.CupMatches.Add(new CupMatch { TeamId = "k-koeln", Competition = "Champions League", OpponentName = "bleibt", KickoffAt = InSeason });
        await _db.SaveChangesAsync();
        _web.Answers["/getmatchdata/dfb/2026"] = $"[{Match(2199, "Viktoria Köln", 65, "1. FC Köln")},{Match(1, "Irgendwer", 2, "Sonstwer")}]";
        _web.Answers["/getmatchdata/uel/2026"] = "[]";
        _web.Answers["/getmatchdata/uel2026/2026"] = $"[{Match(112, "SC Freiburg", 65, "1. FC Köln")}]";

        await new CupMatchesJob(new OpenLigaClient(_web.CreateClient("")), _db, new FixedTime(InSeason), NullLogger<CupMatchesJob>.Instance)
            .RunAsync(default);

        var stored = await _db.CupMatches.OrderBy(match => match.Competition).ThenBy(match => match.TeamId).ToListAsync();
        Assert.Equal(
            [("Champions League", "k-koeln", "bleibt"), ("DFB-Pokal", "k-koeln", "Viktoria Köln"), ("Europa League", "k-freiburg", "1. FC Köln"), ("Europa League", "k-koeln", "SC Freiburg")],
            stored.Select(match => (match.Competition, match.TeamId, match.OpponentName)));
        Assert.Equal(new DateTimeOffset(2026, 11, 4, 19, 45, 0, TimeSpan.Zero), stored[1].KickoffAt);

        static string Match(int id1, string name1, int id2, string name2) =>
            $$$"""{"matchDateTimeUTC":"2026-11-04T19:45:00Z","team1":{"teamId":{{{id1}}},"teamName":"{{{name1}}}"},"team2":{"teamId":{{{id2}}},"teamName":"{{{name2}}}"}}""";
    }

    /// <summary>Die Quelle liefert auch laufende Spiele, dann mit Quoten zum Spielstand.</summary>
    [DatabaseFact]
    public async Task Odds_StayAsTheyWereBeforeTheKickoff()
    {
        var now = DateTimeOffset.UtcNow;
        var running = now.AddMinutes(-40);
        var upcoming = now.AddHours(3);
        _db.LiveMatches.AddRange(
            new LiveMatch { Id = "laeuft", CompetitionId = "1", KickoffAt = running, HomeTeamId = "1", HomeTeamName = "Köln", AwayTeamId = "2", AwayTeamName = "Mainz" },
            new LiveMatch { Id = "kommt", CompetitionId = "1", KickoffAt = upcoming, HomeTeamId = "3", HomeTeamName = "Bremen", AwayTeamId = "4", AwayTeamName = "Schalke" });
        _db.MatchOdds.Add(new MatchOdds
        {
            MatchId = "laeuft", CompetitionId = "1", HomeOdds = 2, HomeWinProbability = 0.5, SourceHomeTeam = "x", SourceAwayTeam = "y", UpdatedAt = running.AddHours(-5),
        });
        await _db.SaveChangesAsync();
        _web.Answers["/v4/sports/soccer_germany_bundesliga/odds/"] =
            $"[{Event("1. FC Köln", "FSV Mainz 05", running)},{Event("Werder Bremen", "FC Schalke 04", upcoming)}]";
        var options = Options.Create(new OddsOptions { ApiKey = "test", BaseUrl = "http://odds.test" });

        await new BettingOddsJob(new OddsApiClient(_web.CreateClient(""), options), options, _db, NullLogger<BettingOddsJob>.Instance).RunAsync(default);

        Assert.Equal([("kommt", 1.05), ("laeuft", 2.0)], (await _db.MatchOdds.OrderBy(odds => odds.MatchId).ToListAsync()).Select(odds => (odds.MatchId, odds.HomeOdds)));

        static string Event(string home, string away, DateTimeOffset kickoff) => $$"""
            {"home_team":"{{home}}","away_team":"{{away}}","commence_time":"{{kickoff.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}}","bookmakers":[{"key":"b","markets":[{"key":"h2h","outcomes":[
            {"name":"{{home}}","price":1.05},{"name":"{{away}}","price":30},{"name":"Draw","price":15}]}]}]}
            """;
    }

    private Task SetPieceTakers(DateTimeOffset now) =>
        new SetPieceTakersJob(new LigaInsiderClient(_web, NullLogger<LigaInsiderClient>.Instance), _db, new FixedTime(now), NullLogger<SetPieceTakersJob>.Instance)
            .RunAsync(default);

    private Task<List<string>> StoredTakersAsync() => _db.SetPieceTakers.Select(taker => taker.PlayerId).OrderBy(id => id).ToListAsync();

    private static IReadOnlyList<(string Name, string Id)> Teams { get; } =
    [
        .. new[]
        {
            "Bayern", "Dortmund", "Leipzig", "Stuttgart", "Hoffenheim", "Leverkusen", "Freiburg", "Frankfurt", "Augsburg",
            "Mainz", "Union Berlin", "M'gladbach", "Hamburg", "Köln", "Bremen", "Schalke", "Elversberg", "Paderborn",
        }.Select((name, index) => (name, $"{index + 1}")),
    ];

    private static string Article(int teams)
    {
        string[] headings =
        [
            "FC Bayern München", "Borussia Dortmund", "RB Leipzig", "VfB Stuttgart", "TSG Hoffenheim", "Bayer 04 Leverkusen", "SC Freiburg",
            "Eintracht Frankfurt", "FC Augsburg", "1. FSV Mainz 05", "1. FC Union Berlin", "Borussia Mönchengladbach", "Hamburger SV", "1. FC Köln",
            "SV Werder Bremen", "FC Schalke 04", "SV Elversberg", "SC Paderborn 07",
        ];
        return $"""<div itemprop="articleBody">{string.Concat(headings.Take(teams).Select(team => $"<h3>{team}</h3><p>Elfmeter: <b>Muster</b>, Unbekannt</p>"))}</div>""";
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
