using KickbaseAssistant.Infrastructure.Monitoring;

namespace KickbaseAssistant.Infrastructure.Tests.Monitoring;

public class ServerMonitorTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 18, 14, 0, 50, TimeSpan.Zero);

    [Fact]
    public void Cpu_CountsWaitingAsIdle_AndGuestsOnlyOnce()
    {
        var cpu = LinuxServer.ParseCpu("cpu  100 10 50 700 40 5 15 20 60 0\ncpu0 1 2 3 4 5 6 7 8 9 10\nbtime 1797611518\n");

        Assert.Equal((200, 940), cpu);
        Assert.Null(LinuxServer.ParseCpu(""));
    }

    [Fact]
    public void StartedAt_ComesFromTheBootTime() =>
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 16, 31, 58, TimeSpan.Zero), LinuxServer.ParseStartedAt("cpu  1 2 3 4 5\nbtime 1797611518\nprocesses 5"));

    [Fact]
    public void MemInfo_IsInBytes()
    {
        var memory = LinuxServer.ParseMemInfo("MemTotal:        8018024 kB\nMemAvailable:    7354628 kB\nHugePages_Total:       0\n");

        Assert.Equal(8018024L * 1024, memory["MemTotal"]);
        Assert.Equal(["MemTotal", "MemAvailable"], memory.Keys);
    }

    [Fact]
    public void Network_LeavesOutVirtualInterfaces()
    {
        const string netDev = """
            Inter-|   Receive                                                |  Transmit
             face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed
                lo:   13000     160    0    0    0     0          0         0    13000     160    0    0    0     0       0          0
              eth0:  670596     265    0    0    0     0          0        17    35842     250    0    0    0     0       0          0
            docker0:     999       9    0    0    0     0          0         0      888       8    0    0    0     0       0          0
              ens3:1000       9    0    0    0     0          0         0      10       8    0    0    0     0       0          0
            """;

        Assert.Equal((671596, 35852), LinuxServer.ParseNetwork(netDev));
    }

    [Fact]
    public void Mounts_OneEntryPerRealDisk()
    {
        const string mounts = """
            proc /proc proc rw 0 0
            /dev/sda1 /mnt/kopie ext4 ro 0 0
            /dev/sda1 / ext4 rw,relatime 0 0
            /dev/loop3 /snap/core/1 squashfs ro 0 0
            /dev/sda15 /boot/efi vfat rw 0 0
            /dev/sdb1 /srv/daten\040neu ext4 rw 0 0
            /dev/sdc /usr/src/abbild ext4 ro,relatime 0 0
            tmpfs /run tmpfs rw 0 0
            """;

        Assert.Equal(["/", "/srv/daten neu"], LinuxServer.ParseMounts(mounts));
        // Im Container liegt "/" auf einem Overlay ohne eigenes Gerät.
        Assert.Equal(["/"], LinuxServer.ParseMounts("overlay / overlay rw 0 0"));
    }

    [Fact]
    public void OsName() => Assert.Equal("Ubuntu 26.04.1 LTS", LinuxServer.ParseOsName("NAME=\"Ubuntu\"\nPRETTY_NAME=\"Ubuntu 26.04.1 LTS\"\n"));

    [Fact]
    public void Tracker_AveragesTheMinuteAndKeepsThePeak()
    {
        var tracker = new ServerLoadTracker();
        var disk = new ServerDisk("/", 30, 100);

        Assert.Null(tracker.Add(Start, Reading(busy: 1000, total: 5000, received: 100), disk));
        Assert.Null(tracker.Current);
        Assert.Null(tracker.Add(Start.AddSeconds(5), Reading(busy: 1080, total: 5100, received: 1100), disk));
        Assert.Equal((80, 200), (tracker.Current!.CpuPercent, tracker.Current.NetworkReceivedPerSecond));

        var sample = tracker.Add(Start.AddSeconds(10), Reading(busy: 1100, total: 5200, received: 1600), disk);

        Assert.NotNull(sample);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 14, 0, 0, TimeSpan.Zero), sample.Minute);
        Assert.Equal((50, 80, 1500), (sample.CpuPercent, sample.CpuPeakPercent, sample.NetworkReceivedBytes));
        Assert.Equal((30, 100), (sample.DiskUsedBytes, sample.DiskTotalBytes));
        Assert.Equal((20, 50), (tracker.Current.CpuPercent, tracker.Current.CpuPercentRecently));
    }

    [Fact]
    public void Tracker_StartsOverAfterASleep()
    {
        var tracker = new ServerLoadTracker();
        tracker.Add(Start, Reading(busy: 0, total: 0, received: 0), null);
        tracker.Add(Start.AddSeconds(5), Reading(busy: 10, total: 100, received: 10), null);

        Assert.Null(tracker.Add(Start.AddHours(8), Reading(busy: 10_000, total: 20_000, received: 1_000_000), null));
        Assert.Null(tracker.Current);
    }

    [Fact]
    public void Services_AreReadFromSystemctl()
    {
        var units = ServiceStatusReader.Parse("""
            Id=kickbaseassistant-api.service
            LoadState=loaded
            ActiveState=active
            SubState=running
            ActiveEnterTimestampMonotonic=60000000
            ActiveExitTimestampMonotonic=0
            MemoryCurrent=69902336
            CPUUsageNSec=5000000000

            Id=kickbaseassistant-worker.service
            LoadState=loaded
            ActiveState=activating
            SubState=auto-restart
            ActiveEnterTimestampMonotonic=60000000
            ActiveExitTimestampMonotonic=120000000
            MemoryCurrent=[not set]
            CPUUsageNSec=18446744073709551615

            Id=postgresql.service
            LoadState=loaded
            ActiveState=active
            SubState=exited

            Id=apache2.service
            LoadState=not-found
            ActiveState=inactive

            Id=postgresql@18-main.service
            LoadState=loaded
            ActiveState=inactive
            """);
        var before = units.Select(unit => unit with { CpuNanoseconds = unit.CpuNanoseconds - 2_500_000_000 }).ToList();

        var services = ServiceStatusReader.ToServices(units, Start, before, TimeSpan.FromSeconds(10));

        Assert.Equal(
        [
            new ServiceStatus("api", "Api", ServiceState.Active, Start.AddMinutes(1), 69902336, 25),
            new ServiceStatus("worker", "Worker", ServiceState.Failed, Start.AddMinutes(2), null, null),
            new ServiceStatus("postgres-18", "Postgres 18", ServiceState.Inactive, null, null, null),
        ], services);
    }

    private static ServerReading Reading(long busy, long total, long received) =>
        new(busy, total, 0.5, 0.4, 0.3, 2000, 8000, 0, 0, received, received);
}
