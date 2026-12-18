using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Monitoring;

public enum ServiceState
{
    Active,
    Inactive,
    Failed,
    Unknown,
}

/// <param name="Since">Läuft seit, bei einem gestoppten Dienst gestoppt seit.</param>
/// <param name="CpuPercent">100 = ein Kern voll ausgelastet; null bei der ersten Abfrage.</param>
public sealed record ServiceStatus(
    string Key, string Label, ServiceState State, DateTimeOffset? Since, long? MemoryBytes, double? CpuPercent);

/// <summary>
/// Fragt systemd nach den Diensten, die die App braucht. Das darf jeder Benutzer, gesteuert wird
/// damit nichts. Ohne systemd (Docker, Windows) bleibt die Liste leer.
/// </summary>
public sealed class ServiceStatusReader(TimeProvider timeProvider, ILogger<ServiceStatusReader> logger)
{
    private const string Postgres = "postgresql.service";
    private const string PostgresCluster = "postgresql@";

    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private static readonly (string Unit, string Key, string Label)[] Known =
    [
        ("kickbaseassistant-api.service", "api", "Api"),
        ("kickbaseassistant-worker.service", "worker", "Worker"),
        (Postgres, "postgres", "Postgres"),
        ("apache2.service", "apache", "Apache"),
    ];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset At, IReadOnlyList<SystemdUnit> Units, IReadOnlyList<ServiceStatus> Services)? _last;
    private bool _unavailable;

    public async Task<IReadOnlyList<ServiceStatus>> GetAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (_last is { } last && now - last.At < MaxAge)
            {
                return last.Services;
            }

            if (_unavailable || await RunAsync(ct) is not { } output)
            {
                return [];
            }

            var units = Parse(output);
            var services = ToServices(units, LinuxServer.ReadHost()?.StartedAt, _last?.Units ?? [], now - (_last?.At ?? now));
            _last = (now, units, services);
            return services;
        }
        finally
        {
            _gate.Release();
        }
    }

    internal sealed record SystemdUnit(string Id, ServiceState State, TimeSpan? SinceBoot, long? MemoryBytes, long? CpuNanoseconds);

    /// <summary>Liest die Ausgabe von "systemctl show": ein Block Name=Wert je Dienst, getrennt durch Leerzeilen.</summary>
    internal static IReadOnlyList<SystemdUnit> Parse(string output)
    {
        var units = new List<SystemdUnit>();
        foreach (var block in output.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var values = block.Split('\n').Select(line => line.Split('=', 2)).Where(pair => pair.Length == 2)
                .GroupBy(pair => pair[0]).ToDictionary(pairs => pairs.Key, pairs => pairs.First()[1]);
            if (!values.TryGetValue("Id", out var id) || values.GetValueOrDefault("LoadState") != "loaded")
            {
                continue;
            }

            var state = values.GetValueOrDefault("ActiveState") switch
            {
                "active" or "reloading" => ServiceState.Active,
                "failed" => ServiceState.Failed,
                // Stürzt ab und wird von systemd immer wieder neu gestartet.
                "activating" when values.GetValueOrDefault("SubState") == "auto-restart" => ServiceState.Failed,
                "inactive" or "deactivating" => ServiceState.Inactive,
                _ => ServiceState.Unknown,
            };
            var microseconds = Number(values.GetValueOrDefault(
                state == ServiceState.Active ? "ActiveEnterTimestampMonotonic" : "ActiveExitTimestampMonotonic"));
            units.Add(new SystemdUnit(
                id, state, microseconds is > 0 ? TimeSpan.FromMicroseconds(microseconds.Value) : null,
                Number(values.GetValueOrDefault("MemoryCurrent")), Number(values.GetValueOrDefault("CPUUsageNSec"))));
        }

        return units;
    }

    internal static IReadOnlyList<ServiceStatus> ToServices(
        IReadOnlyList<SystemdUnit> units, DateTimeOffset? serverStartedAt, IReadOnlyList<SystemdUnit> before, TimeSpan elapsed)
    {
        var services = new List<ServiceStatus>();
        foreach (var (unit, key, label) in Known)
        {
            // Unter Debian und Ubuntu ist postgresql.service nur eine Klammer, die immer "active" meldet;
            // der eigentliche Server läuft als postgresql@<Version>-<Name>.
            var clusters = unit == Postgres
                ? units.Where(candidate => candidate.Id.StartsWith(PostgresCluster, StringComparison.Ordinal)).ToList()
                : [];
            if (clusters.Count > 0)
            {
                services.AddRange(clusters.Select(cluster =>
                {
                    var name = cluster.Id[PostgresCluster.Length..].Replace(".service", "").Replace("-main", "");
                    return ToStatus(cluster, $"{key}-{name}", $"{label} {name}");
                }));
            }
            else if (units.FirstOrDefault(candidate => candidate.Id == unit) is { } found)
            {
                services.Add(ToStatus(found, key, label));
            }
        }

        return services;

        ServiceStatus ToStatus(SystemdUnit unit, string key, string label)
        {
            var used = unit.CpuNanoseconds - before.FirstOrDefault(candidate => candidate.Id == unit.Id)?.CpuNanoseconds;
            return new ServiceStatus(
                key, label, unit.State, serverStartedAt + unit.SinceBoot, unit.MemoryBytes,
                used is >= 0 && elapsed > TimeSpan.Zero ? Math.Round(used.Value / elapsed.TotalNanoseconds * 100, 1) : null);
        }
    }

    private static long? Number(string? text) =>
        long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private async Task<string?> RunAsync(CancellationToken ct)
    {
        var start = new ProcessStartInfo("systemctl") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("show");
        start.ArgumentList.Add(
            "--property=Id,LoadState,ActiveState,SubState,ActiveEnterTimestampMonotonic,ActiveExitTimestampMonotonic,MemoryCurrent,CPUUsageNSec");
        foreach (var unit in Known.Select(service => service.Unit).Append($"{PostgresCluster}*.service"))
        {
            start.ArgumentList.Add(unit);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        try
        {
            using var process = Process.Start(start)!;
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var error = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                if (process.ExitCode == 0)
                {
                    return await output;
                }

                logger.LogInformation("systemd antwortet nicht, die Dienste fehlen auf der Server-Seite: {Error}", (await error).Trim());
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                ct.ThrowIfCancellationRequested();
                logger.LogWarning("systemctl hat nicht innerhalb von {Seconds} Sekunden geantwortet.", Timeout.TotalSeconds);
                return null;
            }
        }
        catch (Win32Exception)
        {
            logger.LogInformation("systemctl gibt es hier nicht, die Dienste fehlen auf der Server-Seite.");
        }

        // Daran ändert sich bis zum nächsten Start nichts.
        _unavailable = true;
        return null;
    }
}
