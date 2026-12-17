using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Prüft regelmäßig, ob Anmeldung und Token-Erneuerung bei Kickbase für jedes Konto noch klappen.
/// Lehnt Kickbase ein gespeichertes Passwort ab, pausiert KickbaseTokenProvider das Konto, bis sich
/// der Benutzer wieder in der App anmeldet.
/// </summary>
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
            try
            {
                using var account = KickbaseAccountContext.Use(user.Id);
                await kickbaseApiClient.GetMeAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Kickbase-Healthcheck für {UserName} fehlgeschlagen", user.Name);
            }
        }

        logger.LogInformation("Kickbase-Healthcheck: {Count} Konto/Konten geprüft.", users.Count);
    }
}
