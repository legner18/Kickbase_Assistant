using System.Collections.Concurrent;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Kickbase;

/// <summary>Für dieses Konto kann gerade nichts bei Kickbase geladen werden.</summary>
public class KickbaseAccountUnavailableException(string message) : Exception(message);

/// <summary>
/// Hält pro Benutzer einen gültigen Kickbase-Token. Läuft er ab, meldet er sich mit dem
/// verschlüsselt gespeicherten Passwort neu an. Lehnt Kickbase das Passwort ab, wird das Konto
/// markiert (<see cref="AppUser.CredentialsRejectedAt"/>) und bis zur nächsten Anmeldung in der App
/// nicht mehr versucht - sonst würde Kickbase das Konto irgendwann sperren.
/// </summary>
public class KickbaseTokenProvider(
    IServiceScopeFactory scopeFactory,
    KickbaseLoginClient loginClient,
    CredentialProtector credentialProtector,
    TimeProvider timeProvider,
    ILogger<KickbaseTokenProvider> logger)
{
    private static readonly TimeSpan RefreshSafetyMargin = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan DefaultUserCacheTime = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, KickbaseLoginResult> _tokens = new();
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();
    private (string? UserId, DateTimeOffset LoadedAt) _defaultUser;

    public async Task<string> GetTokenAsync(string? userId, bool forceRefresh, CancellationToken ct)
    {
        userId ??= await GetDefaultUserIdAsync(ct)
            ?? throw new KickbaseAccountUnavailableException("Es gibt noch kein freigegebenes Kickbase-Konto mit gültigem Passwort.");

        if (!forceRefresh && TryGetCached(userId) is { } cached)
        {
            return cached;
        }

        var gate = _locks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (!forceRefresh && TryGetCached(userId) is { } fresh)
            {
                return fresh;
            }

            var result = await LoginAsync(userId, ct);
            _tokens[userId] = result;
            return result.Token;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Übernimmt den Token aus der Anmeldung in der App, spart einen zweiten Login.</summary>
    public void Remember(string userId, KickbaseLoginResult result) => _tokens[userId] = result;

    public void Forget(string userId)
    {
        _tokens.TryRemove(userId, out _);
        _defaultUser = default;
    }

    private string? TryGetCached(string userId) =>
        _tokens.TryGetValue(userId, out var entry) && timeProvider.GetUtcNow() < entry.ExpiresAt - RefreshSafetyMargin
            ? entry.Token
            : null;

    private async Task<KickbaseLoginResult> LoginAsync(string userId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new KickbaseAccountUnavailableException($"Benutzer {userId} ist unbekannt.");
        if (!user.CanSync)
        {
            throw new KickbaseAccountUnavailableException($"Für {user.Name} kann gerade nichts geladen werden ({user.Status}, Passwort abgelehnt: {user.CredentialsRejectedAt is not null}).");
        }

        var password = credentialProtector.Unprotect(user.Id, user.EncryptedPassword);
        try
        {
            var result = await loginClient.LoginAsync(user.Email, password, ct);
            logger.LogInformation("Kickbase-Login für {UserName} erfolgreich, Token gültig bis {ExpiresAt:O}", user.Name, result.ExpiresAt);
            return result;
        }
        catch (KickbaseLoginRejectedException)
        {
            user.CredentialsRejectedAt = timeProvider.GetUtcNow();
            await dbContext.SaveChangesAsync(ct);
            _defaultUser = default;
            logger.LogWarning("Kickbase lehnt das gespeicherte Passwort von {UserName} ab - Konto pausiert bis zur nächsten Anmeldung in der App.", user.Name);
            throw new KickbaseAccountUnavailableException($"Kickbase lehnt das gespeicherte Passwort von {user.Name} ab.");
        }
    }

    /// <summary>Konto für Daten, die für alle gleich sind: ein Admin, sonst irgendein freigegebenes.</summary>
    private async Task<string?> GetDefaultUserIdAsync(CancellationToken ct)
    {
        var cached = _defaultUser;
        if (cached.UserId is not null && timeProvider.GetUtcNow() - cached.LoadedAt < DefaultUserCacheTime)
        {
            return cached.UserId;
        }

        using var scope = scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await dbContext.Users
            .Where(u => u.Status == AppUserStatus.Approved && u.CredentialsRejectedAt == null && u.EncryptedPassword != "")
            .OrderByDescending(u => u.IsAdmin)
            .ThenBy(u => u.CreatedAt)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(ct);
        _defaultUser = (userId, timeProvider.GetUtcNow());
        return userId;
    }
}
