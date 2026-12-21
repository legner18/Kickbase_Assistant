namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// Schreibsperren für Daten, die sowohl ein regelmäßiger Job als auch der Abgleich nach einem Transfer
/// (TransferFollowUpService) schreibt. Alle lesen erst, was in der DB steht, laden dann bei Kickbase
/// und speichern am Ende. Liefen zwei davon gleichzeitig, legten beide denselben Transfer bzw. dieselbe
/// Kader-Zuordnung an, und einer scheiterte am eindeutigen Index. Die Jobs halten ihre Sperre den ganzen
/// Lauf, der Abgleich wartet notfalls kurz darauf.
///
/// Zwei Sperren, damit der schnelle Sync der eigenen Kader nicht auf die langen Liga-Jobs wartet.
/// Nie beide gleichzeitig halten.
/// </summary>
public sealed class LeagueDataLock
{
    /// <summary>Kader fremder Manager, Liga-Transfers und Manager-Statistiken: LeagueSquadSyncJob, LeagueAnalysisJob.</summary>
    public SemaphoreSlim WriteLock { get; } = new(1, 1);

    /// <summary>Kader und Kontostand der App-Benutzer: OwnSquadSyncJob, MarketValueSnapshotJob. Dazu die Marktwerte nach 22 Uhr (LiveMarketJob).</summary>
    public SemaphoreSlim OwnSquadLock { get; } = new(1, 1);
}
