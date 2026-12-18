using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <summary>
/// Misst alle fünf Sekunden, wie ausgelastet der Server ist, und speichert daraus eine Zeile je Minute
/// für den Verlauf. Läuft in der Api, damit die Server-Seite auch dann etwas zeigt, wenn der Worker
/// steht. Alte Zeilen räumt <see cref="MonitoringWriter"/> weg.
/// </summary>
public sealed class ServerMonitor(
    IServiceScopeFactory scopeFactory, ServiceStatusReader services, TimeProvider timeProvider, ILogger<ServerMonitor> logger)
    : BackgroundService
{
    /// <summary>So viele Minuten warten auf die Datenbank, falls sie gerade nicht antwortet.</summary>
    private const int MaxUnsaved = 120;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly ServerLoadTracker _tracker = new();
    private readonly List<ServerSample> _unsaved = [];
    private volatile ServerLoad? _current;
    private bool _failing;

    /// <summary>null in den ersten Sekunden nach dem Start und wenn es keine Messwerte gibt.</summary>
    public ServerLoad? Current => _current;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (LinuxServer.Read() is null)
        {
            logger.LogInformation("Keine Messwerte zur Auslastung des Servers - die gibt es nur unter Linux.");
            return;
        }

        using var timer = new PeriodicTimer(Interval, timeProvider);
        try
        {
            do
            {
                await MeasureAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Die Api wird beendet.
        }
    }

    private async Task MeasureAsync(CancellationToken ct)
    {
        if (LinuxServer.Read() is not { } reading)
        {
            return;
        }

        var sample = _tracker.Add(timeProvider.GetUtcNow(), reading, LinuxServer.ReadDisks().FirstOrDefault());
        _current = _tracker.Current;
        if (sample is null)
        {
            return;
        }

        _unsaved.Add(sample);
        try
        {
            // Damit die Seite beim Öffnen gleich weiß, wie viel die Dienste zuletzt gerechnet haben.
            await services.GetAsync(ct);
            await SaveAsync(ct);
            _failing = false;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (!_failing)
            {
                logger.LogWarning(ex, "Auslastung des Servers konnte nicht gespeichert werden - wird jede Minute neu versucht.");
            }

            _failing = true;
            _unsaved.RemoveRange(0, Math.Max(0, _unsaved.Count - MaxUnsaved));
        }
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var from = _unsaved[0].Minute;
        // Nach einem schnellen Neustart kann die Minute schon gespeichert sein.
        var saved = await dbContext.ServerSamples.Where(sample => sample.Minute >= from).Select(sample => sample.Minute).ToListAsync(ct);
        dbContext.ServerSamples.AddRange(_unsaved.ExceptBy(saved, sample => sample.Minute));
        await dbContext.SaveChangesAsync(ct);
        _unsaved.Clear();
    }
}
