namespace KickbaseAssistant.Domain.Players;

/// <summary>Wo Kickbases tägliches Marktwert-Update gerade steht.</summary>
public enum MarketValueUpdatePhase
{
    /// <summary>Vor 22 Uhr oder schon vorbei: geladene Marktwerte sagen nichts Neues.</summary>
    None,

    /// <summary>Das Update läuft. Ein unveränderter Marktwert kann noch der alte sein.</summary>
    Running,

    /// <summary>Das Update ist durch: ein unveränderter Marktwert ist wirklich unverändert.</summary>
    Done,
}

/// <summary>
/// Zeitfenster rund um das Marktwert-Update um 22 Uhr deutscher Zeit, in dem ein ohnehin geladener
/// Transfermarkt die neuen Marktwerte verrät (MarketValueUpdateService). Es endet vor dem Lauf über
/// alle Bundesliga-Spieler um 23:05 Uhr (BundesligaMarketValueJob), der den Rest nachträgt.
/// </summary>
public static class MarketValueUpdateWindow
{
    /// <summary>Ab hier gilt das Update als abgeschlossen, wie der letzte Lauf des MarketValueSnapshotJob.</summary>
    private const int DoneMinute = 45;

    public static MarketValueUpdatePhase PhaseAt(DateTimeOffset time, TimeZoneInfo timeZone)
    {
        var local = TimeZoneInfo.ConvertTime(time, timeZone);
        if (local.Hour != MarketValuePredictor.DailyUpdateHour)
        {
            return MarketValueUpdatePhase.None;
        }

        return local.Minute < DoneMinute ? MarketValueUpdatePhase.Running : MarketValueUpdatePhase.Done;
    }
}
