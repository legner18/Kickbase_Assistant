using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Kickbase;
using KickbaseAssistant.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KickbaseAssistant.Worker;

/// <summary>
/// Übernahme aus der Zeit mit nur einem Konto: Stehen Kickbase:Email und Kickbase:Password noch in
/// der Konfiguration, meldet der Worker dieses Konto beim Start einmal an - genau wie eine Anmeldung
/// in der App. Dadurch lädt der Server nach dem Umstieg sofort weiter, und das Konto, dem die
/// übernommenen Daten gehören, wird Admin. Danach können die beiden Werte entfernt werden.
/// </summary>
public class ConfiguredAccountImporter(
    IServiceScopeFactory scopeFactory,
    IOptions<KickbaseOptions> kickbaseOptions,
    CredentialProtector credentialProtector,
    ILogger<ConfiguredAccountImporter> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var email = kickbaseOptions.Value.Email.Trim();
        var password = kickbaseOptions.Value.Password;
        if (email.Length == 0 || password.Length == 0)
        {
            return;
        }

        if (!credentialProtector.IsConfigured)
        {
            logger.LogWarning("Kickbase-Zugangsdaten stehen in der Konfiguration, aber Accounts:EncryptionKey fehlt - Konto wird nicht übernommen.");
            return;
        }

        try
        {
            using var scope = scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var alreadyUsable = await dbContext.SyncUsers().AnyAsync(u => u.Email.ToLower() == email.ToLower(), stoppingToken);
            if (alreadyUsable)
            {
                return;
            }

            var signIn = scope.ServiceProvider.GetRequiredService<KickbaseSignInService>();
            var result = await signIn.SignInAsync(email, password, stoppingToken);
            logger.LogInformation("Kickbase-Konto aus der Konfiguration übernommen: {Outcome} ({UserName}).", result.Outcome, result.User?.Name);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Kickbase-Konto aus der Konfiguration konnte nicht übernommen werden.");
        }
    }
}
