using System.Net;
using KickbaseAssistant.Api.Tests;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Worker.Tests;

/// <summary>Vornamen werden nur für Spieler nachgeladen, die sich im Verein den Nachnamen teilen.</summary>
public class FirstNameTests(WorkerDatabase database) : IClassFixture<WorkerDatabase>, IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly StubKickbase _kickbase = new();
    private AppDbContext _db = null!;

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
            Id = "u1", Name = "Eins", Email = "eins@test.local", Status = AppUserStatus.Approved, EncryptedPassword = "x", CreatedAt = Now,
        });
        _db.Leagues.Add(new League { Id = "l1", Name = "Testliga", CompetitionId = "1" });
        _db.LeagueMembers.Add(new LeagueMember { LeagueId = "l1", UserId = "u1" });
        Player("said", "El Mala", "koeln");
        Player("malek", "El Mala", "koeln").FirstName = "Malek";
        Player("mueller1", "Müller", "koeln");
        Player("mueller2", "Müller", "mainz");
        Player("weg", "Müller", "mainz").LastSeenAt = Now.AddDays(-30);
        await _db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }
    }

    [DatabaseFact]
    public async Task OnlyNamesakesOfOneTeam_AreAskedFor()
    {
        _kickbase.Answers["/v4/leagues/l1/players/said"] = """{"i":"said","fn":" Said ","ln":"El Mala"}""";

        await FillAsync();
        await FillAsync();

        Assert.Equal(["/v4/leagues/l1/players/said"], _kickbase.Reads);
        Assert.Equal("Said", await FirstNameAsync("said"));
        Assert.Null(await FirstNameAsync("mueller1"));
    }

    [DatabaseTheory]
    [InlineData("""{"i":"said","n":"El Mala"}""")]
    [InlineData("""{"fn":null}""")]
    [InlineData(null)]
    public async Task MissingAnswer_ChangesNothing(string? answer)
    {
        if (answer is not null)
        {
            _kickbase.Answers["/v4/leagues/l1/players/said"] = answer;
        }
        else
        {
            _kickbase.Failures["/v4/leagues/l1/players/said"] = HttpStatusCode.TooManyRequests;
        }

        await FillAsync();

        Assert.Null(await FirstNameAsync("said"));
        Assert.Equal("Malek", await FirstNameAsync("malek"));
    }

    private Task FillAsync() =>
        new PlayerFirstNameService(new KickbaseApiClient(_kickbase), _db, new FixedTime(Now), NullLogger<PlayerFirstNameService>.Instance)
            .FillMissingAsync(default);

    private Task<string?> FirstNameAsync(string id) =>
        _db.Players.AsNoTracking().Where(player => player.Id == id).Select(player => player.FirstName).SingleAsync();

    private Player Player(string id, string name, string teamId) =>
        _db.Players.Add(new Player { Id = id, Name = name, TeamId = teamId, Position = 3, CompetitionId = 1, LastSeenAt = Now }).Entity;
}
