using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Kickbase.Dtos;
using KickbaseAssistant.Infrastructure.Leagues;
using KickbaseAssistant.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Users;

public enum SignInOutcome
{
    Approved,
    Pending,
    Blocked,

    /// <summary>Kickbase kennt E-Mail und Passwort nicht.</summary>
    Rejected,
}

public record KickbaseSignInResult(SignInOutcome Outcome, AppUser? User);

/// <summary>
/// Anmeldung mit Kickbase-Zugangsdaten: prüft sie bei Kickbase, legt das Konto an oder aktualisiert
/// es und speichert das Passwort verschlüsselt, damit der Worker für das Konto weiter laden kann.
///
/// Freigabe: Das erste Konto wird Admin. Bei einem bestehenden System ohne Admin ist das nur das
/// Konto, dem die übernommenen Daten gehören (Mitgliedschaften aus der Migration) - so kann sich
/// beim Ausrollen niemand Fremdes vordrängeln. Alle weiteren Konten warten auf Freigabe.
/// </summary>
public class KickbaseSignInService(
    AppDbContext dbContext,
    KickbaseLoginClient loginClient,
    KickbaseApiClient kickbaseApiClient,
    KickbaseTokenProvider tokenProvider,
    CredentialProtector credentialProtector,
    LeagueSyncService leagueSyncService,
    AlertPushService alertPushService,
    TimeProvider timeProvider,
    ILogger<KickbaseSignInService> logger)
{
    public async Task<KickbaseSignInResult> SignInAsync(string email, string password, CancellationToken ct)
    {
        email = email.Trim();
        KickbaseLoginResult login;
        try
        {
            login = await loginClient.LoginAsync(email, password, ct);
        }
        catch (KickbaseLoginRejectedException)
        {
            return new KickbaseSignInResult(SignInOutcome.Rejected, null);
        }

        KickbaseUserDto me;
        using (KickbaseAccountContext.UseToken(login.Token))
        {
            me = await kickbaseApiClient.GetMeAsync(ct);
        }

        var now = timeProvider.GetUtcNow();
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == me.Id, ct);
        var isNew = user is null;
        if (user is null)
        {
            user = new AppUser { Id = me.Id, Email = email, Name = me.Name, CreatedAt = now };
            dbContext.Users.Add(user);
        }

        user.Email = email;
        user.Name = me.Name;
        user.EncryptedPassword = credentialProtector.Protect(user.Id, password);
        user.CredentialsRejectedAt = null;
        user.LastLoginAt = now;
        user.KickbaseCheckedAt = now;
        user.KickbaseCheckError = null;

        if (user.Status != AppUserStatus.Blocked && await MayBecomeFirstAdminAsync(user.Id, ct))
        {
            user.Status = AppUserStatus.Approved;
            user.IsAdmin = true;
            logger.LogInformation("{UserName} ist der erste Admin.", user.Name);
        }

        await dbContext.SaveChangesAsync(ct);
        tokenProvider.Forget(user.Id);
        tokenProvider.Remember(user.Id, login);

        // Ligen sofort laden, wenn das Konto noch keine hat - sonst macht das der stündliche Liga-Sync
        // im Worker (dort gilt auch Kickbase:OnlyLeagueId).
        if (user.Status == AppUserStatus.Approved && !await dbContext.LeagueMembers.AnyAsync(m => m.UserId == user.Id, ct))
        {
            try
            {
                await leagueSyncService.SyncAsync(user.Id, ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Ligen von {UserName} konnten bei der Anmeldung nicht geladen werden.", user.Name);
            }
        }
        else if (isNew && user.Status == AppUserStatus.Pending)
        {
            logger.LogInformation("Neues Konto {UserName} wartet auf Freigabe.", user.Name);
            await alertPushService.SendToAdminsAsync(
                "Neues Konto wartet",
                $"{user.Name} möchte den Kickbase Assistant nutzen. Unter „Mehr“ freigeben.",
                "mehr",
                ct);
        }

        var outcome = user.Status switch
        {
            AppUserStatus.Approved => SignInOutcome.Approved,
            AppUserStatus.Blocked => SignInOutcome.Blocked,
            _ => SignInOutcome.Pending,
        };
        return new KickbaseSignInResult(outcome, user);
    }

    private async Task<bool> MayBecomeFirstAdminAsync(string userId, CancellationToken ct)
    {
        if (await dbContext.Users.AnyAsync(u => u.IsAdmin && u.Status == AppUserStatus.Approved && u.Id != userId, ct))
        {
            return false;
        }

        var hasAnyMembers = await dbContext.LeagueMembers.AnyAsync(ct);
        return !hasAnyMembers || await dbContext.LeagueMembers.AnyAsync(m => m.UserId == userId, ct);
    }
}
