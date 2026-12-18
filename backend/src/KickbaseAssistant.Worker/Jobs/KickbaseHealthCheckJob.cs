using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Monitoring;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Prüft regelmäßig, ob Anmeldung und Token-Erneuerung bei Kickbase für jedes Konto noch klappen.
/// Lehnt Kickbase ein gespeichertes Passwort ab, pausiert KickbaseTokenProvider das Konto, bis sich
/// der Benutzer wieder in der App anmeldet. Das Ergebnis je Konto steht im Admin-Bereich.
/// </summary>
[JobInfo("Kickbase-Login prüfen", "Prüft für jedes Konto, ob die Anmeldung bei Kickbase noch funktioniert.")]
public class KickbaseHealthCheckJob(
    KickbaseApiClient kickbaseApiClient,
    AppDbContext dbContext,
    ILogger<KickbaseHealthCheckJob> logger) : IJob
{
    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var users = await dbContext.SyncUsers().Select(u => new { u.Id, u.Name }).ToListAsync(ct);
        if (users.Count == 0)
        {
            logger.LogWarning("Kickbase-Healthcheck: noch kein freigegebenes Konto - bitte in der App mit dem Kickbase-Konto anmelden.");
            return;
        }

        foreach (var user in users)
        {
            string? error = null;
            try
            {
                using var account = KickbaseAccountContext.Use(user.Id);
                await kickbaseApiClient.GetMeAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogError(ex, "Kickbase-Healthcheck für {UserName} fehlgeschlagen", user.Name);
                error = LogText.Describe(ex, AppUser.MaxCheckErrorLength);
            }

            await dbContext.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(
                update => update
                    .SetProperty(u => u.KickbaseCheckedAt, DateTimeOffset.UtcNow)
                    .SetProperty(u => u.KickbaseCheckError, error),
                ct);
        }

        logger.LogInformation("Kickbase-Healthcheck: {Count} Konto/Konten geprüft.", users.Count);
    }
}
