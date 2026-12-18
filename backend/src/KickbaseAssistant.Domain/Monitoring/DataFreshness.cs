namespace KickbaseAssistant.Domain.Monitoring;

public enum DataState
{
    Ok,

    /// <summary>Vorhanden, aber älter, als es nach dem Zeitplan des Workers sein dürfte.</summary>
    Stale,

    Missing,

    /// <summary>Ohne Erwartung, z. B. vorgemerkte Gebote oder Daten archivierter Ligen.</summary>
    Info,
}

/// <summary>
/// Ab wann ein Datenstand als veraltet gilt. Die Grenzen folgen dem längsten regulären Abstand
/// zweier Läufe (siehe Zeitplan in Worker/Program.cs) plus etwas Luft, damit die Nachtpause der
/// Jobs nicht jeden Morgen als Problem erscheint.
/// </summary>
public static class DataFreshness
{
    /// <summary>Kader-Sync alle 2 Minuten, Pause von 1 bis 7 Uhr.</summary>
    public static readonly TimeSpan Squad = TimeSpan.FromHours(8);

    /// <summary>Kontostand-Wächter stündlich.</summary>
    public static readonly TimeSpan Balance = TimeSpan.FromHours(2.5);

    /// <summary>Transfermarkt-Scan alle 2 Stunden von 8 bis 22 Uhr und um 22:30 Uhr.</summary>
    public static readonly TimeSpan MarketScan = TimeSpan.FromHours(11);

    /// <summary>Liga-Analyse alle 30 Minuten.</summary>
    public static readonly TimeSpan ManagerStats = TimeSpan.FromHours(2);

    /// <summary>LigaInsider-Aufstellungen um 9, 13 und 18 Uhr.</summary>
    public static readonly TimeSpan LineupPredictions = TimeSpan.FromHours(17);

    /// <summary>LigaInsider schreibt täglich; zwei Tage ohne Meldung heißt, dass das Auslesen nicht mehr klappt.</summary>
    public static readonly TimeSpan News = TimeSpan.FromDays(2);

    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public static DataState ByAge(DateTimeOffset? latest, TimeSpan maxAge, DateTimeOffset now) =>
        latest is null ? DataState.Missing : now - latest > maxAge ? DataState.Stale : DataState.Ok;

    /// <summary>
    /// Für welchen Tag spätestens Marktwerte da sein müssen: Kickbase rechnet um 22 Uhr neu, der Worker
    /// holt die Werte bis 22:45 Uhr - ab 23 Uhr also für heute, davor für gestern.
    /// </summary>
    public static DateOnly ExpectedMarketValueDate(DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, GermanyTimeZone);
        var today = DateOnly.FromDateTime(local.DateTime);
        return local.Hour >= 23 ? today : today.AddDays(-1);
    }
}
