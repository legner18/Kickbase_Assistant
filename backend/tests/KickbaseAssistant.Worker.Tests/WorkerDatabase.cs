using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Worker.Tests;

/// <summary>Braucht das Testkonto in Postgres, das tools/backend.sh test einrichtet; ohne wird übersprungen.</summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute() => Skip = WorkerDatabase.SkipReason;
}

/// <inheritdoc cref="DatabaseFactAttribute"/>
public sealed class DatabaseTheoryAttribute : TheoryAttribute
{
    public DatabaseTheoryAttribute() => Skip = WorkerDatabase.SkipReason;
}

/// <summary>Eine eigene, frisch migrierte und leere Datenbank, die danach wieder gelöscht wird.</summary>
public sealed class WorkerDatabase : IAsyncLifetime
{
    private static readonly string? ServerConnection = Environment.GetEnvironmentVariable("KB_TEST_DATABASE");

    public static string? SkipReason { get; } = string.IsNullOrWhiteSpace(ServerConnection)
        ? "KB_TEST_DATABASE fehlt - tools/backend.sh test richtet das Testkonto in Postgres ein."
        : null;

    private readonly string _connection = $"{ServerConnection};Database=kbtest_worker_{Guid.NewGuid().ToString("N")[..12]}";

    public AppDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_connection).Options);

    public async Task InitializeAsync()
    {
        if (SkipReason is null)
        {
            await using var dbContext = CreateDbContext();
            await dbContext.Database.MigrateAsync();
        }
    }

    public async Task DisposeAsync()
    {
        if (SkipReason is null)
        {
            await using var dbContext = CreateDbContext();
            await dbContext.Database.EnsureDeletedAsync();
        }
    }
}
