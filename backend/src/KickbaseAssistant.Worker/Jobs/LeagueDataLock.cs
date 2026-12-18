namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Schreibsperre für die Kader fremder Manager, die Liga-Transfers und die Manager-Statistiken.
/// LeagueSquadSyncJob und LeagueAnalysisJob lesen erst, was in der DB steht, laden dann bei Kickbase
/// und speichern am Ende; der Abgleich nach einem Transfer (TransferFollowUpService) schreibt dieselben
/// Zeilen. Liefen zwei davon gleichzeitig, legten beide denselben Transfer bzw. dieselbe
/// Kader-Zuordnung an, und einer scheiterte am eindeutigen Index. Die Jobs halten die Sperre den ganzen
/// Lauf, der Abgleich wartet notfalls kurz darauf.
/// </summary>
public sealed class LeagueDataLock
{
    public SemaphoreSlim WriteLock { get; } = new(1, 1);
}
