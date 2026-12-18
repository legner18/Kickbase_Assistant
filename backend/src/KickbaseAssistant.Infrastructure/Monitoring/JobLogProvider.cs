using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Infrastructure.Monitoring;

/// <summary>
/// Gibt Log-Meldungen aus dem eigenen Code an <see cref="JobMonitor"/> weiter, zusätzlich zum normalen
/// Log. Fremde Bibliotheken bleiben außen vor: was dort schiefgeht, kommt als Ausnahme ohnehin an.
/// </summary>
[ProviderAlias("JobMonitor")]
public sealed class JobLogProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) =>
        categoryName.StartsWith("KickbaseAssistant.", StringComparison.Ordinal) ? new JobLogger() : NullLogger.Instance;

    public void Dispose()
    {
    }

    private sealed class JobLogger : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Information and < LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                JobMonitor.Report(logLevel, formatter(state, exception), exception);
            }
        }
    }
}
