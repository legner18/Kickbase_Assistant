using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Auth;
using KickbaseAssistant.Domain.Leagues;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Domain.Players;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Auth;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace KickbaseAssistant.Api.Tests;

[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFixture>
{
    public const string Name = "Api mit Datenbank";
}

/// <summary>Braucht das Testkonto in Postgres, das tools/backend.sh test einrichtet; ohne wird übersprungen.</summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute() => Skip = ApiFixture.SkipReason;
}

/// <inheritdoc cref="DatabaseFactAttribute"/>
public sealed class DatabaseTheoryAttribute : TheoryAttribute
{
    public DatabaseTheoryAttribute() => Skip = ApiFixture.SkipReason;
}

/// <summary>
/// Die echte Api mit einer eigenen, frisch migrierten Postgres-Datenbank und der Nur-Lese-Rolle aus
/// demselben Skript wie auf dem Server. Danach wird beides wieder gelöscht.
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string AdminId = "admin1";
    public const string MemberId = "member1";
    public const string PendingId = "pending1";
    public const string LeagueId = "league1";

    // Was nie nach außen darf. Eindeutige Texte, damit sich jede Antwort danach durchsuchen lässt.
    public const string EncryptedPassword = "v1:geheim-passwort";
    public const string PushEndpoint = "https://push.example/geheim-endpoint";
    public const string PushKey = "geheim-p256dh";
    public const string PushAuth = "geheim-auth";

    private static readonly string? ServerConnection = Environment.GetEnvironmentVariable("KB_TEST_DATABASE");

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly string _suffix = Guid.NewGuid().ToString("N")[..12];
    private WebApplicationFactory<AdminController>? _factory;

    public static string? SkipReason { get; } = string.IsNullOrWhiteSpace(ServerConnection)
        ? "KB_TEST_DATABASE fehlt - tools/backend.sh test richtet das Testkonto in Postgres ein."
        : null;

    public string AdminToken { get; } = SessionTokens.Create();
    public string MemberToken { get; } = SessionTokens.Create();

    /// <summary>Alles, was in keiner Antwort stehen darf.</summary>
    public IReadOnlyList<string> Secrets =>
        [EncryptedPassword, PushEndpoint, PushKey, PushAuth, SessionTokens.Hash(AdminToken), SessionTokens.Hash(MemberToken)];

    private string DatabaseName => $"kbtest_{_suffix}";
    private string ReadOnlyRole => $"kbtest_readonly_{_suffix}";
    public string OwnerConnection => With(builder => builder.Database = DatabaseName);
    public string ReadOnlyConnection => With(builder =>
    {
        builder.Database = DatabaseName;
        builder.Username = ReadOnlyRole;
        builder.Password = "nur-lesen";
    });

    public WebApplicationFactory<AdminController> Factory => _factory!;

    public async Task InitializeAsync()
    {
        if (SkipReason is not null)
        {
            return;
        }

        await ExecuteAsync(With(builder => builder.Database = "postgres"), $"CREATE DATABASE {DatabaseName}");
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.Database.MigrateAsync();
            Seed(dbContext);
            await dbContext.SaveChangesAsync();
        }

        await ExecuteAsync(
            OwnerConnection,
            $"SELECT set_config('kb.readonly_role', '{ReadOnlyRole}', false)",
            RoleScript(),
            $"ALTER ROLE {ReadOnlyRole} PASSWORD 'nur-lesen'",
            "ANALYZE");
        _factory = CreateFactory(ReadOnlyConnection);
    }

    public async Task DisposeAsync()
    {
        if (_factory is null)
        {
            return;
        }

        await _factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ExecuteAsync(
            With(builder => builder.Database = "postgres"),
            $"DROP DATABASE {DatabaseName} WITH (FORCE)",
            $"DROP ROLE {ReadOnlyRole}");
    }

    /// <param name="readOnlyConnection">null: wie auf einem Server ohne eingerichteten Nur-Lese-Zugang.</param>
    public WebApplicationFactory<AdminController> CreateFactory(string? readOnlyConnection) =>
        new WebApplicationFactory<AdminController>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Default", OwnerConnection);
            builder.UseSetting("ConnectionStrings:ReadOnly", readOnlyConnection);
            // Kein Test darf das echte Kickbase erreichen.
            builder.UseSetting("Kickbase:BaseUrl", "http://127.0.0.1:9");
        });

    public HttpClient ClientWith(string? token, WebApplicationFactory<AdminController>? factory = null)
    {
        var client = (factory ?? Factory).CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(OwnerConnection).Options);

    public static async Task ExecuteAsync(string connectionString, params string[] statements)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var statement in statements)
        {
            await using var command = new NpgsqlCommand(statement, connection);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static string RoleScript()
    {
        using var stream = typeof(ApiFixture).Assembly.GetManifestResourceStream("readonly-role.sql")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string With(Action<NpgsqlConnectionStringBuilder> change)
    {
        var builder = new NpgsqlConnectionStringBuilder(ServerConnection);
        change(builder);
        return builder.ConnectionString;
    }

    private void Seed(AppDbContext dbContext)
    {
        var now = DateTimeOffset.UtcNow;
        dbContext.Users.AddRange(
            new AppUser
            {
                Id = AdminId, Name = "Anna Admin", Email = "admin@test.local", Status = AppUserStatus.Approved, IsAdmin = true,
                EncryptedPassword = EncryptedPassword, CreatedAt = now.AddDays(-30), LastLoginAt = now.AddDays(-1), KickbaseCheckedAt = now,
            },
            new AppUser
            {
                Id = MemberId, Name = "Max Mitglied", Email = "member@test.local", Status = AppUserStatus.Approved,
                EncryptedPassword = EncryptedPassword, CreatedAt = now.AddDays(-10), KickbaseCheckedAt = now, KickbaseCheckError = "HTTP 500",
            },
            new AppUser
            {
                Id = PendingId, Name = "Paula Wartend", Email = "pending@test.local", EncryptedPassword = EncryptedPassword, CreatedAt = now,
            });
        dbContext.AuthSessions.AddRange(
            Session(AdminId, AdminToken, "Chrome unter Windows", now), Session(MemberId, MemberToken, "Android-App", now));
        dbContext.PushDevices.Add(new PushDevice
        {
            UserId = AdminId, Channel = PushChannel.WebPush, Endpoint = PushEndpoint, P256dh = PushKey, Auth = PushAuth,
            CreatedAt = now.AddDays(-5), LastSeenAt = now,
        });

        dbContext.Leagues.Add(new League { Id = LeagueId, Name = "Testliga", CompetitionId = "1" });
        dbContext.LeagueMembers.AddRange(
            new LeagueMember { LeagueId = LeagueId, UserId = AdminId }, new LeagueMember { LeagueId = LeagueId, UserId = MemberId });
        for (var number = 1; number <= 3; number++)
        {
            var player = new Player
            {
                Id = $"p{number}", Name = $"Spieler {number}", TeamId = "t1", TeamName = number == 3 ? null : "Verein", LastSeenAt = now,
                MarketValue = number * 1_000_000, Position = number,
            };
            player.MarketValueSnapshots.Add(new MarketValueSnapshot
            {
                PlayerId = player.Id, Date = DateOnly.FromDateTime(now.UtcDateTime), MarketValue = player.MarketValue,
            });
            dbContext.Players.Add(player);
            dbContext.SquadMemberships.Add(new SquadMembership
            {
                LeagueId = LeagueId, ManagerId = AdminId, ManagerName = "Anna Admin", PlayerId = player.Id,
            });
        }

        dbContext.LeagueBalanceStatuses.AddRange(
            new LeagueBalanceStatus { UserId = AdminId, LeagueId = LeagueId, NextKickoffAt = now.AddDays(1), UpdatedAt = now },
            new LeagueBalanceStatus { UserId = MemberId, LeagueId = LeagueId, NextKickoffAt = now.AddDays(1), UpdatedAt = now.AddDays(-2) });
    }

    private static AuthSession Session(string userId, string token, string deviceName, DateTimeOffset now) => new()
    {
        UserId = userId, TokenHash = SessionTokens.Hash(token), DeviceName = deviceName, Client = AuthClient.Web,
        CreatedAt = now.AddDays(-1), LastUsedAt = now, ExpiresAt = now.AddDays(30),
    };
}
