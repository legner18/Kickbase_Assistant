using KickbaseAssistant.Domain.Notifications;

namespace KickbaseAssistant.Domain.Tests.Notifications;

public class PushDeviceTests
{
    private static PushDevice NewDevice() => new() { UserId = "u1", Endpoint = "https://fcm.googleapis.com/fcm/send/x", P256dh = "p", Auth = "a" };

    [Fact]
    public void NewDevice_HasAllAlertsEnabledExceptLeagueTransfer()
    {
        var device = NewDevice();

        Assert.Equal(Enum.GetValues<AlertKind>().Where(kind => kind != AlertKind.LeagueTransfer), device.GetEnabledAlerts());
        Assert.False(device.IsAlertEnabled(AlertKind.LeagueTransfer));
    }

    [Fact]
    public void AlertKind_NewKindsAreAppended()
    {
        // Die Bitmaske hängt an den Zahlenwerten; Migration Phase4MarketAlerts rechnet mit diesen Bits.
        Assert.Equal(6, (int)AlertKind.OfferReceived);
        Assert.Equal(7, (int)AlertKind.TransferResult);
        Assert.Equal(8, (int)AlertKind.LeagueTransfer);
        Assert.Equal(1 << 8, PushDevice.DefaultMutedAlerts);
    }

    [Fact]
    public void SetEnabledAlerts_MutesOnlyTheOthers()
    {
        var device = NewDevice();

        device.SetEnabledAlerts([AlertKind.Lineup, AlertKind.Balance]);

        Assert.True(device.IsAlertEnabled(AlertKind.Lineup));
        Assert.True(device.IsAlertEnabled(AlertKind.Balance));
        Assert.False(device.IsAlertEnabled(AlertKind.SellAlert));
        Assert.False(device.IsAlertEnabled(AlertKind.DailySummary));
        Assert.Equal([AlertKind.Lineup, AlertKind.Balance], device.GetEnabledAlerts());
    }

    [Fact]
    public void SetEnabledAlerts_LeagueTransfer_CanBeSwitchedOn()
    {
        var device = NewDevice();

        device.SetEnabledAlerts([AlertKind.LeagueTransfer]);

        Assert.True(device.IsAlertEnabled(AlertKind.LeagueTransfer));
        Assert.False(device.IsAlertEnabled(AlertKind.OfferReceived));
    }

    [Fact]
    public void SetEnabledAlerts_None_MutesEveryKind()
    {
        var device = NewDevice();

        device.SetEnabledAlerts([]);

        Assert.Equal(0b1_1111_1111, device.MutedAlerts);
        Assert.Empty(device.GetEnabledAlerts());
    }

    [Theory]
    // 23-7 Uhr, über Mitternacht. Zeiten in UTC, Dezember = MEZ (UTC+1).
    [InlineData(23, 7, "2026-12-17T21:59:00Z", false)] // 22:59
    [InlineData(23, 7, "2026-12-17T22:00:00Z", true)] // 23:00
    [InlineData(23, 7, "2026-12-18T02:30:00Z", true)] // 03:30
    [InlineData(23, 7, "2026-12-18T05:59:00Z", true)] // 06:59
    [InlineData(23, 7, "2026-12-18T06:00:00Z", false)] // 07:00
    // 13-15 Uhr am selben Tag.
    [InlineData(13, 15, "2026-12-17T12:00:00Z", true)] // 13:00
    [InlineData(13, 15, "2026-12-17T14:00:00Z", false)] // 15:00
    // Sommerzeit: Juli = MESZ (UTC+2).
    [InlineData(23, 7, "2026-07-01T21:30:00Z", true)] // 23:30
    [InlineData(23, 7, "2026-07-01T20:30:00Z", false)] // 22:30
    public void IsQuietAt_UsesGermanLocalTime(int from, int to, string utc, bool expected)
    {
        var device = NewDevice();
        device.QuietHoursEnabled = true;
        device.QuietFromHour = from;
        device.QuietToHour = to;

        Assert.Equal(expected, device.IsQuietAt(DateTimeOffset.Parse(utc)));
    }

    [Fact]
    public void IsQuietAt_FalseWhenDisabledOrEmptyWindow()
    {
        var disabled = NewDevice();
        disabled.QuietFromHour = 0;
        disabled.QuietToHour = 23;

        var empty = NewDevice();
        empty.QuietHoursEnabled = true;
        empty.QuietFromHour = 8;
        empty.QuietToHour = 8;

        var noon = DateTimeOffset.Parse("2026-12-17T11:00:00Z");
        Assert.False(disabled.IsQuietAt(noon));
        Assert.False(empty.IsQuietAt(noon));
    }
}
