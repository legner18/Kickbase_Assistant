using KickbaseAssistant.Domain.Monitoring;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <param name="CpuPercentRecently">Mittel der letzten fünf Minuten.</param>
public sealed record ServerLoad(
    double CpuPercent, double CpuPercentRecently, double Load1, double Load5, double Load15,
    long MemoryUsedBytes, long MemoryTotalBytes, long SwapUsedBytes, long SwapTotalBytes,
    double NetworkReceivedPerSecond, double NetworkSentPerSecond);

/// <summary>
/// Macht aus den Zählerständen von <see cref="LinuxServer"/> die aktuelle Auslastung und eine Zeile je
/// Minute. /proc zählt seit dem Start des Servers, deshalb zählt immer der Abstand zweier Messungen.
/// </summary>
internal sealed class ServerLoadTracker
{
    private static readonly TimeSpan RecentPeriod = TimeSpan.FromMinutes(5);

    /// <summary>Danach (z. B. Rechner im Ruhezustand) fängt die Messung neu an.</summary>
    private static readonly TimeSpan LongestGap = TimeSpan.FromMinutes(1);

    private readonly Queue<(DateTimeOffset At, long Busy, long Total)> _recent = [];
    private (DateTimeOffset At, ServerReading Reading)? _previous;
    private DateTimeOffset _minute;
    private long _busy;
    private long _total;
    private double _peak;
    private long _received;
    private long _sent;

    public ServerLoad? Current { get; private set; }

    /// <returns>Die fertige Zeile, wenn mit dieser Messung eine Minute zu Ende ging.</returns>
    public ServerSample? Add(DateTimeOffset now, ServerReading reading, ServerDisk? disk)
    {
        if (_previous is not { } previous || now - previous.At > LongestGap || now <= previous.At)
        {
            _previous = (now, reading);
            _recent.Clear();
            Current = null;
            StartMinute(now);
            return null;
        }

        var before = previous.Reading;
        var busy = Math.Max(0, reading.CpuBusy - before.CpuBusy);
        var total = Math.Max(0, reading.CpuTotal - before.CpuTotal);
        // Verschwindet eine Netzwerkkarte, springen die Zähler zurück.
        var received = Math.Max(0, reading.NetworkReceivedBytes - before.NetworkReceivedBytes);
        var sent = Math.Max(0, reading.NetworkSentBytes - before.NetworkSentBytes);
        var seconds = (now - previous.At).TotalSeconds;
        var cpu = Percent(busy, total);

        _previous = (now, reading);
        _recent.Enqueue((now, busy, total));
        while (now - _recent.Peek().At > RecentPeriod)
        {
            _recent.Dequeue();
        }

        Current = new ServerLoad(
            cpu, Percent(_recent.Sum(part => part.Busy), _recent.Sum(part => part.Total)), reading.Load1, reading.Load5, reading.Load15,
            reading.MemoryUsedBytes, reading.MemoryTotalBytes, reading.SwapUsedBytes, reading.SwapTotalBytes,
            received / seconds, sent / seconds);

        _busy += busy;
        _total += total;
        _peak = Math.Max(_peak, cpu);
        _received += received;
        _sent += sent;
        if (MinuteOf(now) == _minute)
        {
            return null;
        }

        var sample = new ServerSample
        {
            Minute = _minute,
            CpuPercent = Percent(_busy, _total),
            CpuPeakPercent = _peak,
            MemoryUsedBytes = reading.MemoryUsedBytes,
            MemoryTotalBytes = reading.MemoryTotalBytes,
            SwapUsedBytes = reading.SwapUsedBytes,
            DiskUsedBytes = disk?.UsedBytes ?? 0,
            DiskTotalBytes = disk?.TotalBytes ?? 0,
            NetworkReceivedBytes = _received,
            NetworkSentBytes = _sent,
        };
        StartMinute(now);
        return sample;
    }

    private void StartMinute(DateTimeOffset now)
    {
        _minute = MinuteOf(now);
        (_busy, _total, _peak, _received, _sent) = (0, 0, 0, 0, 0);
    }

    private static DateTimeOffset MinuteOf(DateTimeOffset time) =>
        new(time.UtcTicks - time.UtcTicks % TimeSpan.TicksPerMinute, TimeSpan.Zero);

    private static double Percent(long busy, long total) => total <= 0 ? 0 : Math.Round(Math.Clamp(100.0 * busy / total, 0, 100), 1);
}
