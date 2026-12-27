using System.Net;
using System.Text.Json;
using KickbaseAssistant.Api.Tests;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Worker.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Worker.Tests;

/// <summary>
/// Der Transfermarkt-Scan gegen eine echte Datenbank und ein nachgebautes Kickbase. Jeder Test läuft in
/// einer Transaktion, die nie abgeschlossen wird.
/// </summary>
public class TransferMarketScanTests(WorkerDatabase database) : IClassFixture<WorkerDatabase>, IAsyncLifetime
{
    private const string MarketPath = "/v4/leagues/l1/market";
    private const string TablePath = "/v4/competitions/1/table";
    private const string MatchdaysPath = "/v4/competitions/1/matchdays";

    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;
    private readonly StubKickbase _kickbase = new();
    private AppDbContext _db = null!;

    /// <summary>"kader" gehört u1, "neu" steht auf dem Markt; bewertet ist noch der Stand davor.</summary>
    public async Task InitializeAsync()
    {
        if (WorkerDatabase.SkipReason is not null)
        {
            return;
        }

        _db = database.CreateDbContext();
        await _db.Database.BeginTransactionAsync();
        _db.Users.Add(new AppUser
        {
            Id = "u1", Name = "Eins", Email = "eins@test.local", Status = AppUserStatus.Approved, EncryptedPassword = "x", CreatedAt = _now,
        });
        _db.Leagues.Add(new League { Id = "l1", Name = "Testliga", CompetitionId = "1" });
        _db.LeagueMembers.Add(new LeagueMember { LeagueId = "l1", UserId = "u1" });
        foreach (var id in new[] { "kader", "alt", "neu" })
        {
            _db.Players.Add(new Player { Id = id, Name = id, TeamId = "t1", Position = 2, CompetitionId = 1, MarketValue = 1_000_000, LastSeenAt = _now });
        }

        _db.SquadMemberships.Add(new SquadMembership { LeagueId = "l1", ManagerId = "u1", ManagerName = "Eins", PlayerId = "kader" });
        _db.MarketScanResults.Add(new MarketScanResult { LeagueId = "l1", PlayerId = "alt", OverallScore = 77 });
        _db.SquadPlayerScores.Add(new SquadPlayerScore { UserId = "u1", LeagueId = "l1", PlayerId = "kader", OverallScore = 66 });
        await _db.SaveChangesAsync();

        Answer(MarketPath, new[]
        {
            new { i = "neu", n = "Neu", tid = "t1", pos = 2, mv = 1_000_000, prc = 1_100_000, exs = 3600 },
        });
        Answer(TablePath, new[]
        {
            new { tid = "t2", tn = "Zwei", cpl = 1 }, new { tid = "t1", tn = "Eins", cpl = 2 },
            new { tid = "t3", tn = "Drei", cpl = 3 }, new { tid = "t4", tn = "Vier", cpl = 4 },
        });
        // Der 14. Spieltag läuft: t2 gegen t3 ist angepfiffen, t1 gegen t4 kommt morgen.
        Answer(MatchdaysPath, new[]
        {
            new { day = 13, it = new[] { Match(13, "t1", "t2", -168), Match(13, "t3", "t4", -168) } },
            new { day = 14, it = new[] { Match(14, "t2", "t3", -1), Match(14, "t1", "t4", 24) } },
            new { day = 15, it = new[] { Match(15, "t3", "t1", 168), Match(15, "t4", "t2", 168) } },
        });
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseTheory]
    [InlineData(MarketPath)]
    [InlineData(TablePath)]
    [InlineData(MatchdaysPath)]
    public async Task KickbaseFails_OldRatingsStay(string failingPath)
    {
        _kickbase.Failures[failingPath] = HttpStatusCode.ServiceUnavailable;

        await ScanAsync();

        Assert.Contains(failingPath, _kickbase.Reads);
        Assert.Equal([("alt", 77.0)], await MarketRatingsAsync());
        Assert.Equal([("kader", 66.0)], await SquadRatingsAsync());
    }

    [DatabaseFact]
    public async Task NewRatings_ReplaceTheOldOnes()
    {
        Predict("neu", StartingChance.Expected, LineupStatus.Starting, hoursAgo: 1);
        Predict("neu", StartingChance.RuledOut, LineupStatus.Out, hoursAgo: 5);
        await _db.SaveChangesAsync();

        await ScanAsync();

        // Ohne Marktwertverlauf zählt das Momentum 50. Startchance 80 bzw. ohne Prognose 50.
        // Restprogramm: Platz 4 und Platz 3 von 4 Vereinen, also 87,5.
        Assert.Equal([("neu", Math.Round((50 + 80 + 87.5) / 3, 2))], await MarketRatingsAsync());
        Assert.Equal([("kader", Math.Round((50 + 50 + 87.5) / 3, 2))], await SquadRatingsAsync());
    }

    [DatabaseFact]
    public async Task RemainingFixtures_ContainOpenMatchesOfTheRunningMatchday()
    {
        await ScanAsync();

        var fixtures = (await _db.TeamFixtures.AsNoTracking().OrderBy(fixture => fixture.TeamId).ThenBy(fixture => fixture.MatchdayNumber).ToListAsync())
            .Select(fixture => (fixture.TeamId, fixture.MatchdayNumber, fixture.OpponentTeamId));
        Assert.Equal(
            [("t1", 14, "t4"), ("t1", 15, "t3"), ("t2", 15, "t4"), ("t3", 15, "t1"), ("t4", 14, "t1"), ("t4", 15, "t2")], fixtures);
    }

    private Task ScanAsync()
    {
        var client = new KickbaseApiClient(_kickbase);
        return new TransferMarketScanJob(
            client, new MarketPlayerScorer(client, _db, NullLogger<MarketPlayerScorer>.Instance), new MarketScanState(), _db,
            NullLogger<TransferMarketScanJob>.Instance).ScanAsync(default);
    }

    private async Task<List<(string, double)>> MarketRatingsAsync() =>
        (await _db.MarketScanResults.AsNoTracking().ToListAsync()).ConvertAll(row => (row.PlayerId, Math.Round(row.OverallScore, 2)));

    private async Task<List<(string, double)>> SquadRatingsAsync() =>
        (await _db.SquadPlayerScores.AsNoTracking().ToListAsync()).ConvertAll(row => (row.PlayerId, Math.Round(row.OverallScore, 2)));

    private void Predict(string playerId, StartingChance chance, LineupStatus status, int hoursAgo) =>
        _db.LineupPredictions.Add(new LineupPrediction
        {
            PlayerId = playerId, StartProbability = chance, Status = status, Source = "Test", ScrapedAt = _now.AddHours(-hoursAgo),
        });

    private void Answer(string path, object items) => _kickbase.Answers[path] = JsonSerializer.Serialize(new { it = items });

    private object Match(int day, string home, string away, int inHours) =>
        new { mi = $"{day}-{home}", day, dt = _now.AddHours(inHours), t1 = home, t2 = away };
}
