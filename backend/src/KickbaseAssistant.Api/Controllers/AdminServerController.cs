using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>Wie ausgelastet der Server ist, gerade eben und im Verlauf. Nur für Admins.</summary>
[ApiController]
[Route("api/admin/server")]
[Authorize(Policy = SessionAuthDefaults.AdminPolicy)]
public class AdminServerController(
    AppDbContext dbContext, ServerMonitor monitor, ServiceStatusReader serviceStatusReader, TimeProvider timeProvider) : ControllerBase
{
    /// <summary>Mögliche Zeiträume und der Abstand der Punkte, damit ein Diagramm rund 300 davon hat.</summary>
    private static readonly Dictionary<int, int> StepMinutesByHours = new() { [1] = 1, [24] = 5, [7 * 24] = 30, [14 * 24] = 60 };

    public record LoadInfo(
        double CpuPercent, ServerLevel CpuLevel, double Load1, double Load5, double Load15,
        long MemoryUsedBytes, long MemoryTotalBytes, ServerLevel MemoryLevel, long SwapUsedBytes, long SwapTotalBytes,
        double NetworkReceivedPerSecond, double NetworkSentPerSecond);

    public record DiskInfo(string Mount, long UsedBytes, long TotalBytes, ServerLevel Level);

    public record DatabaseInfo(long SizeBytes, int Connections, int MaxConnections);

    public record HistoryPoint(
        DateTimeOffset Time, double CpuPercent, double CpuPeakPercent, double MemoryPercent, double DiskPercent,
        double NetworkReceivedPerSecond, double NetworkSentPerSecond);

    /// <param name="Available">false: hier gibt es keine Messwerte (nur unter Linux).</param>
    public record ServerOverview(
        DateTimeOffset CheckedAt, bool Available, ServerHost? Host, LoadInfo? Now, IReadOnlyList<DiskInfo> Disks,
        IReadOnlyList<ServiceStatus> Services, DatabaseInfo Database, IReadOnlyList<HistoryPoint> History, int HistoryStepMinutes);

    [HttpGet]
    public async Task<ActionResult<ServerOverview>> Get(CancellationToken ct, int hours = 24)
    {
        if (!StepMinutesByHours.TryGetValue(hours, out var stepMinutes))
        {
            return Problem(
                $"Diesen Zeitraum gibt es nicht. Möglich sind {string.Join(", ", StepMinutesByHours.Keys)} Stunden.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var now = timeProvider.GetUtcNow();
        var host = LinuxServer.ReadHost();
        return new ServerOverview(
            now,
            host is not null,
            host,
            monitor.Current is { } load ? ToInfo(load) : null,
            LinuxServer.ReadDisks()
                .Select(disk => new DiskInfo(disk.Mount, disk.UsedBytes, disk.TotalBytes, ServerHealth.Disk(disk.UsedBytes, disk.TotalBytes)))
                .ToList(),
            await serviceStatusReader.GetAsync(ct),
            await LoadDatabaseAsync(ct),
            await LoadHistoryAsync(now.AddHours(-hours), TimeSpan.FromMinutes(stepMinutes), ct),
            stepMinutes);
    }

    private static LoadInfo ToInfo(ServerLoad load) => new(
        load.CpuPercent, ServerHealth.Cpu(load.CpuPercentRecently), load.Load1, load.Load5, load.Load15,
        load.MemoryUsedBytes, load.MemoryTotalBytes, ServerHealth.Memory(load.MemoryUsedBytes, load.MemoryTotalBytes),
        load.SwapUsedBytes, load.SwapTotalBytes, Math.Round(load.NetworkReceivedPerSecond), Math.Round(load.NetworkSentPerSecond));

    private async Task<DatabaseInfo> LoadDatabaseAsync(CancellationToken ct) =>
        await dbContext.Database.SqlQuery<DatabaseInfo>(
            $"""
             SELECT pg_database_size(current_database()) AS "SizeBytes",
                    (SELECT coalesce(sum(numbackends), 0)::int FROM pg_stat_database) AS "Connections",
                    current_setting('max_connections')::int AS "MaxConnections"
             """).SingleAsync(ct);

    /// <summary>Fasst die Minuten zu gleich langen Abschnitten zusammen. Abschnitte ohne Messung fehlen.</summary>
    private async Task<IReadOnlyList<HistoryPoint>> LoadHistoryAsync(DateTimeOffset from, TimeSpan step, CancellationToken ct) =>
        await dbContext.Database.SqlQuery<HistoryPoint>(
            $"""
             SELECT date_bin({step}, "Minute", TIMESTAMPTZ '2000-01-01 00:00:00+00') AS "Time",
                    round(avg("CpuPercent")::numeric, 1)::float8 AS "CpuPercent",
                    max("CpuPeakPercent") AS "CpuPeakPercent",
                    round(coalesce(avg(100.0 * "MemoryUsedBytes" / nullif("MemoryTotalBytes", 0)), 0), 1)::float8 AS "MemoryPercent",
                    round(coalesce(avg(100.0 * "DiskUsedBytes" / nullif("DiskTotalBytes", 0)), 0), 1)::float8 AS "DiskPercent",
                    round(avg("NetworkReceivedBytes") / 60)::float8 AS "NetworkReceivedPerSecond",
                    round(avg("NetworkSentBytes") / 60)::float8 AS "NetworkSentPerSecond"
             FROM "ServerSamples"
             WHERE "Minute" >= {from}
             GROUP BY 1
             ORDER BY 1
             """).ToListAsync(ct);
}
