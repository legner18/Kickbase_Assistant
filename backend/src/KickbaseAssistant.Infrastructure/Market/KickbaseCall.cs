using System.Text.Json;
using KickbaseAssistant.Infrastructure.Kickbase;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Market;

/// <summary>
/// Führt einen Kickbase-Aufruf im Konto des Benutzers aus (<see cref="KickbaseAccountContext"/>) und
/// macht aus Kickbase-Fehlern eine <see cref="MarketActionException"/> mit 502 und deutschem Text;
/// den Antworttext von Kickbase schreibt es ins Log.
/// </summary>
public static class KickbaseCall
{
    public const string BlockedMessage = "Kickbase blockt gerade zu viele Anfragen. Bitte ein paar Minuten warten.";

    public static async Task RunAsync(string userId, string action, Func<Task> call, ILogger logger) =>
        await RunAsync(userId, action, async () =>
        {
            await call();
            return true;
        }, logger);

    public static async Task<T> RunAsync<T>(string userId, string action, Func<Task<T>> call, ILogger logger)
    {
        try
        {
            using (KickbaseAccountContext.Use(userId))
            {
                return await call();
            }
        }
        catch (KickbaseRequestException ex)
        {
            logger.LogWarning("Kickbase lehnte \"{Action}\" ab: HTTP {Status} auf {Path}: {Body}", action, (int?)ex.StatusCode, ex.Path, ex.Body);
            throw new MarketActionException(502, ex.UserMessage);
        }
        catch (KickbaseAccountUnavailableException ex)
        {
            logger.LogWarning("Kickbase-Aufruf \"{Action}\" ohne nutzbares Konto: {Message}", action, ex.Message);
            throw new MarketActionException(502, "Dein Kickbase-Konto ist gerade nicht nutzbar - bitte neu anmelden.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException
                                   && ex is not OperationCanceledException { CancellationToken.IsCancellationRequested: true })
        {
            logger.LogWarning(ex, "Kickbase-Aufruf \"{Action}\" fehlgeschlagen.", action);
            throw new MarketActionException(502, KickbaseApiClient.IsBlockedResponse(ex)
                ? BlockedMessage
                : "Kickbase ist gerade nicht erreichbar. Bitte später noch einmal versuchen.");
        }
    }
}
