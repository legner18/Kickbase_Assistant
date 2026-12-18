using System.Globalization;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <summary>Werte und fortlaufende Zähler aus /proc zu einem Zeitpunkt.</summary>
public sealed record ServerReading(
    long CpuBusy, long CpuTotal, double Load1, double Load5, double Load15,
    long MemoryUsedBytes, long MemoryTotalBytes, long SwapUsedBytes, long SwapTotalBytes,
    long NetworkReceivedBytes, long NetworkSentBytes);

public sealed record ServerDisk(string Mount, long UsedBytes, long TotalBytes);

public sealed record ServerHost(string? Os, int Cores, DateTimeOffset? StartedAt, bool RebootRequired);

/// <summary>
/// Liest die Auslastung aus /proc, ohne Zusatzprogramm und ohne besondere Rechte. Gibt es die
/// Dateien nicht (Windows), kommt überall null oder eine leere Liste zurück.
/// </summary>
public static class LinuxServer
{
    // Interne Netze: dort liefe derselbe Verkehr ein zweites Mal durch.
    private static readonly string[] VirtualInterfaces = ["lo", "docker", "br-", "veth", "virbr", "tun", "tap", "wg"];

    public static ServerReading? Read()
    {
        if (TryReadFile("/proc/stat") is not { } stat || ParseCpu(stat) is not { } cpu
            || TryReadFile("/proc/meminfo") is not { } memInfo)
        {
            return null;
        }

        var load = ParseLoad(TryReadFile("/proc/loadavg") ?? "");
        var memory = ParseMemInfo(memInfo);
        var (received, sent) = ParseNetwork(TryReadFile("/proc/net/dev") ?? "");
        var total = memory.GetValueOrDefault("MemTotal");
        var swap = memory.GetValueOrDefault("SwapTotal");
        return new ServerReading(
            cpu.Busy, cpu.Total, load.One, load.Five, load.Fifteen,
            // "Available" zählt den Dateicache als frei, denn den gibt Linux bei Bedarf sofort her.
            total - memory.GetValueOrDefault("MemAvailable", total), total,
            swap - memory.GetValueOrDefault("SwapFree", swap), swap,
            received, sent);
    }

    public static ServerHost? ReadHost() => TryReadFile("/proc/stat") is { } stat
        ? new ServerHost(
            ParseOsName(TryReadFile("/etc/os-release") ?? ""), Environment.ProcessorCount, ParseStartedAt(stat),
            File.Exists("/run/reboot-required"))
        : null;

    /// <summary>Die Laufwerke des Servers, das mit dem System zuerst.</summary>
    public static IReadOnlyList<ServerDisk> ReadDisks()
    {
        if (TryReadFile("/proc/mounts") is not { } mounts)
        {
            return [];
        }

        var disks = new List<ServerDisk>();
        foreach (var mount in ParseMounts(mounts))
        {
            try
            {
                var drive = new DriveInfo(mount);
                var used = drive.TotalSize - drive.TotalFreeSpace;
                // Wie bei df: Was nur root noch belegen darf, gilt nicht als frei.
                var total = used + drive.AvailableFreeSpace;
                if (total > 0)
                {
                    disks.Add(new ServerDisk(mount, used, total));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Laufwerk ist gerade weg oder gesperrt - die anderen trotzdem zeigen.
            }
        }

        return disks;
    }

    internal static (long Busy, long Total)? ParseCpu(string stat)
    {
        // cpu  user nice system idle iowait irq softirq steal guest guest_nice (guest steckt schon in user)
        var fields = stat.Split('\n')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 6 || fields[0] != "cpu")
        {
            return null;
        }

        var times = fields.Skip(1).Take(8).Select(Number).ToList();
        var total = times.Sum();
        return (total - times[3] - times[4], total);
    }

    internal static DateTimeOffset? ParseStartedAt(string stat)
    {
        var line = stat.Split('\n').FirstOrDefault(line => line.StartsWith("btime ", StringComparison.Ordinal));
        return line is null ? null : DateTimeOffset.FromUnixTimeSeconds(Number(line["btime ".Length..].Trim()));
    }

    /// <summary>Alle Werte, die in kB angegeben sind, umgerechnet in Bytes.</summary>
    internal static Dictionary<string, long> ParseMemInfo(string memInfo)
    {
        var values = new Dictionary<string, long>();
        foreach (var line in memInfo.Split('\n'))
        {
            if (line.Split(':') is [var name, var value] && value.Trim().Split(' ') is [var amount, "kB"])
            {
                values[name] = Number(amount) * 1024;
            }
        }

        return values;
    }

    internal static (double One, double Five, double Fifteen) ParseLoad(string loadAverage)
    {
        var fields = loadAverage.Split(' ');
        return fields.Length < 3 ? default : (Decimal(fields[0]), Decimal(fields[1]), Decimal(fields[2]));

        static double Decimal(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    internal static (long Received, long Sent) ParseNetwork(string netDev)
    {
        long received = 0, sent = 0;
        foreach (var line in netDev.Split('\n'))
        {
            var colon = line.IndexOf(':');
            var name = colon < 0 ? "" : line[..colon].Trim();
            var fields = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (name.Length == 0 || fields.Length < 9
                || VirtualInterfaces.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            received += Number(fields[0]);
            sent += Number(fields[8]);
        }

        return (received, sent);
    }

    /// <summary>Ein Eintrag je echtem Laufwerk; weitere Einhängepunkte desselben Laufwerks zählen nicht extra.</summary>
    internal static IReadOnlyList<string> ParseMounts(string mounts)
    {
        var found = mounts.Split('\n')
            .Select(line => line.Split(' '))
            .Where(fields => fields.Length >= 4 && fields[0].StartsWith("/dev/", StringComparison.Ordinal)
                && fields[2] is not ("squashfs" or "iso9660" or "vfat")
                // Nur lesbare Abbilder sind immer randvoll, das sagt nichts über den Platz auf dem Server.
                && (fields[1] == "/" || !fields[3].Split(',').Contains("ro")))
            .GroupBy(fields => fields[0])
            .Select(device => device.Select(fields => fields[1].Replace("\\040", " ")).MinBy(mount => mount.Length)!)
            .Distinct()
            .OrderBy(mount => mount, StringComparer.Ordinal)
            .ToList();
        return found.Count > 0 ? found : ["/"];
    }

    internal static string? ParseOsName(string osRelease) =>
        osRelease.Split('\n')
            .Where(line => line.StartsWith("PRETTY_NAME=", StringComparison.Ordinal))
            .Select(line => line["PRETTY_NAME=".Length..].Trim().Trim('"'))
            .FirstOrDefault();

    private static long Number(string text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static string? TryReadFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
