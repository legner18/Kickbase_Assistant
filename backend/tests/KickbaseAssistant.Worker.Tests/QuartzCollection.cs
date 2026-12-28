using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quartz;
using Quartz.Logging;

namespace KickbaseAssistant.Worker.Tests;

/// <summary>Tests mit einem eigenen Quartz laufen nacheinander und holen ihren Scheduler hier.</summary>
[CollectionDefinition(Name)]
public sealed class QuartzCollection
{
    public const string Name = "Quartz";

    /// <summary>
    /// Quartz merkt sich den Logger des vorigen Schedulers für den ganzen Prozess. Dessen
    /// Dienst-Container ist im nächsten Test schon beendet, der Zugriff darauf würde scheitern.
    /// </summary>
    public static Task<IScheduler> GetSchedulerAsync(IServiceProvider provider)
    {
        LogContext.SetCurrentLogProvider(NullLoggerFactory.Instance);
        return provider.GetRequiredService<ISchedulerFactory>().GetScheduler();
    }
}
