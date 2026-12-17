namespace KickbaseAssistant.Domain.Notifications;

public enum NewsPushScope
{
    All,
    Squad,
    Off,
}

/// <summary>Arten von Kickbase-Alarmen, die sich pro Gerät einzeln abschalten lassen.</summary>
public enum AlertKind
{
    /// <summary>Aufstellungs-Wächter: Startelf-Prognose eines eigenen Spielers hat sich geändert.</summary>
    Lineup,

    /// <summary>Verkaufs-Alarm: Marktwert eines eigenen Spielers droht zu fallen.</summary>
    SellAlert,

    /// <summary>Kontostand vor Anpfiff und Deadline-Verkaufsplan.</summary>
    Balance,

    /// <summary>Tore, Karten und andere Live-Ereignisse eigener Spieler.</summary>
    LiveEvent,

    /// <summary>Führungswechsel am laufenden Spieltag.</summary>
    LiveLead,

    /// <summary>Tägliche Zusammenfassung.</summary>
    DailySummary,

    // Neue Arten nur hinten anhängen: die Bitmaske in PushDevice.MutedAlerts hängt an der Reihenfolge.

    /// <summary>Ein anderer Manager bietet auf einen eigenen Spieler auf dem Transfermarkt.</summary>
    OfferReceived,

    /// <summary>Eine Listung mit eigenem Gebot ist zu Ende: Spieler gekauft oder kein Zuschlag.</summary>
    TransferResult,

    /// <summary>Transfer eines anderen Managers in der Liga. Muss man selbst einschalten.</summary>
    LeagueTransfer,
}

/// <summary>Über welchen Dienst ein Gerät seine Benachrichtigungen bekommt.</summary>
public enum PushChannel
{
    /// <summary>Browser bzw. installierte Web-App (VAPID).</summary>
    WebPush,

    /// <summary>Android-App über Firebase Cloud Messaging.</summary>
    Fcm,
}

/// <summary>Ein Browser, eine installierte Web-App oder die Android-App mit aktivem Push-Abo.</summary>
public class PushDevice
{
    private static readonly TimeZoneInfo GermanyTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    public long Id { get; set; }

    /// <summary>Benutzer (Kickbase-User-Id), dem die Zeile gehört.</summary>
    public required string UserId { get; set; }
    public PushChannel Channel { get; set; } = PushChannel.WebPush;

    /// <summary>Web-Push: Adresse des Push-Dienstes. FCM: der Registrierungs-Token der App.</summary>
    public required string Endpoint { get; set; }

    /// <summary>Nur Web-Push: Schlüssel zum Verschlüsseln; bei FCM leer.</summary>
    public required string P256dh { get; set; }

    /// <summary>Nur Web-Push; bei FCM leer.</summary>
    public required string Auth { get; set; }
    public NewsPushScope NewsScope { get; set; } = NewsPushScope.All;

    /// <summary>
    /// Alarm-Arten, die man selbst einschalten muss: neue Geräte haben sie aus, bestehende hat die
    /// Migration Phase4MarketAlerts abgeschaltet.
    /// </summary>
    public static readonly int DefaultMutedAlerts = Bit(AlertKind.LeagueTransfer);

    /// <summary>
    /// Bitmaske der abgeschalteten <see cref="AlertKind"/>s. Gespeichert wird bewusst, was aus ist:
    /// neue Alarm-Arten sind damit für bestehende Geräte automatisch an - außer eine Migration
    /// schaltet sie ab (siehe <see cref="DefaultMutedAlerts"/>).
    /// </summary>
    public int MutedAlerts { get; set; } = DefaultMutedAlerts;

    /// <summary>In den Ruhezeiten kommen Benachrichtigungen weiter an, aber ohne Ton und Vibration.</summary>
    public bool QuietHoursEnabled { get; set; }

    /// <summary>Beginn der Ruhezeit, volle Stunde deutscher Zeit (0-23).</summary>
    public int QuietFromHour { get; set; } = 23;

    /// <summary>Ende der Ruhezeit, volle Stunde deutscher Zeit (0-23), exklusiv.</summary>
    public int QuietToHour { get; set; } = 7;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }

    public bool IsAlertEnabled(AlertKind kind) => (MutedAlerts & Bit(kind)) == 0;

    public IReadOnlyList<AlertKind> GetEnabledAlerts() => Enum.GetValues<AlertKind>().Where(IsAlertEnabled).ToList();

    public void SetEnabledAlerts(IEnumerable<AlertKind> enabled)
    {
        var enabledSet = enabled.ToHashSet();
        MutedAlerts = Enum.GetValues<AlertKind>()
            .Where(kind => !enabledSet.Contains(kind))
            .Aggregate(0, (mask, kind) => mask | Bit(kind));
    }

    /// <summary>Ob <paramref name="moment"/> in die Ruhezeit fällt; die Zeit darf über Mitternacht gehen.</summary>
    public bool IsQuietAt(DateTimeOffset moment)
    {
        if (!QuietHoursEnabled || QuietFromHour == QuietToHour)
        {
            return false;
        }

        var hour = TimeZoneInfo.ConvertTime(moment, GermanyTimeZone).Hour;
        return QuietFromHour < QuietToHour
            ? hour >= QuietFromHour && hour < QuietToHour
            : hour >= QuietFromHour || hour < QuietToHour;
    }

    private static int Bit(AlertKind kind) => 1 << (int)kind;
}
