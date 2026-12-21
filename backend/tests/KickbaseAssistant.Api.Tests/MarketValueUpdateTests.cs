using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Tests;

/// <summary>Neue Marktwerte aus dem Transfermarkt nach dem 22-Uhr-Update, in einer Transaktion ohne Abschluss.</summary>
[Collection(ApiCollection.Name)]
public class MarketValueUpdateTests(ApiFixture api) : IAsyncLifetime
{
    // Fern von den Schnappschüssen, die ApiFixture für heute anlegt.
    private static readonly DateOnly Today = new(2030, 1, 15);
    private static readonly DateTimeOffset DuringUpdate = new(2030, 1, 15, 22, 3, 0, TimeSpan.FromHours(1));
    private static readonly DateTimeOffset AfterUpdate = new(2030, 1, 15, 22, 46, 0, TimeSpan.FromHours(1));

    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        if (ApiFixture.SkipReason is null)
        {
            _db = api.CreateDbContext();
            await _db.Database.BeginTransactionAsync();
            Snapshot("p1", Today.AddDays(-1), 1_000_000);
            Snapshot("p2", Today.AddDays(-1), 2_000_000);
            Snapshot("p3", Today.AddDays(-3), 3_000_000);
            _db.MarketScanResults.Add(new MarketScanResult { LeagueId = ApiFixture.LeagueId, PlayerId = "p1", DayChangeAbs = -5, DayChangePercent = -1 });
            await _db.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task ChangedValues_ArriveDuringTheUpdate()
    {
        Assert.Equal(1, await ApplyAsync(DuringUpdate, p1: 1_050_000, p2: 2_000_000));

        Assert.Equal([("p1", 1_050_000, 50_000)], await TodaysSnapshots());
        Assert.Equal(1_050_000, await _db.Players.Where(player => player.Id == "p1").Select(player => player.MarketValue).SingleAsync());
        var row = await _db.MarketScanResults.AsNoTracking().SingleAsync(result => result.PlayerId == "p1");
        Assert.Equal((50_000, 5.0), (row.DayChangeAbs!.Value, Math.Round(row.DayChangePercent!.Value, 6)));

        // Eine Minute später gibt es für denselben Spieler nichts mehr zu tun.
        Assert.Equal(0, await ApplyAsync(DuringUpdate.AddMinutes(1), p1: 1_050_000, p2: 2_000_000));
    }

    [DatabaseFact]
    public async Task UnchangedValues_CountAsZeroOnceTheUpdateIsOver()
    {
        Assert.Equal(2, await ApplyAsync(AfterUpdate, p1: 1_000_000, p2: 1_990_000));

        Assert.Equal([("p1", 1_000_000, 0), ("p2", 1_990_000, -10_000)], await TodaysSnapshots());
    }

    [DatabaseFact]
    public async Task BeforeTheUpdate_NothingIsWritten()
    {
        Assert.Equal(0, await ApplyAsync(DuringUpdate.AddMinutes(-10), p1: 1_050_000, p2: 2_100_000));

        Assert.Empty(await TodaysSnapshots());
    }

    /// <summary>"p3" hat gestern keinen Schnappschuss, "neu" gibt es noch gar nicht.</summary>
    private Task<int> ApplyAsync(DateTimeOffset loadedAt, int p1, int p2) => new MarketValueUpdateService(_db).ApplyAsync(
        new Dictionary<string, int> { ["p1"] = p1, ["p2"] = p2, ["p3"] = 3_300_000, ["neu"] = 500_000 }, loadedAt, default);

    private async Task<List<(string, int, int)>> TodaysSnapshots() =>
        (await _db.MarketValueSnapshots.AsNoTracking().Where(snapshot => snapshot.Date == Today).OrderBy(snapshot => snapshot.PlayerId).ToListAsync())
            .ConvertAll(snapshot => (snapshot.PlayerId, snapshot.MarketValue, snapshot.MarketValueChange));

    private void Snapshot(string playerId, DateOnly date, int marketValue) =>
        _db.MarketValueSnapshots.Add(new MarketValueSnapshot { PlayerId = playerId, Date = date, MarketValue = marketValue });
}
