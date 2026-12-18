using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Infrastructure.Monitoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KickbaseAssistant.Infrastructure.Tests.Monitoring;

public class JobMonitorTests
{
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 18, 14, 10, 0, TimeSpan.Zero));
    private readonly ILogger _logger = new JobLogProvider().CreateLogger("KickbaseAssistant.Worker.Jobs.TestJob");
    private readonly JobMonitor _monitor;

    public JobMonitorTests()
    {
        _monitor = new JobMonitor(_time);
        _monitor.Register(
        [
            new MonitoredJob("Oft", "Oft", "", "jede Minute", Grouped: true, null),
            new MonitoredJob("Selten", "Selten", "", "täglich", Grouped: false, null),
        ]);
    }

    [Fact]
    public async Task SuccessfulRun_KeepsTheLastLogMessage()
    {
        await RunAsync("Selten", () =>
        {
            _logger.LogInformation("Anfang");
            _time.Advance(TimeSpan.FromSeconds(3));
            _logger.LogInformation("{Count} Ligen geprüft", 2);
        });

        var run = Assert.Single(_monitor.TakeChanges().Runs);
        Assert.Equal((JobOutcome.Succeeded, "2 Ligen geprüft", 3000), (run.Outcome, run.Message, run.DurationMs));
    }

    [Fact]
    public async Task LoggedWarning_MakesTheRunAWarning()
    {
        // So machen es die meisten Jobs: Fehler je Liga abfangen, loggen, weitermachen.
        await RunAsync("Selten", () =>
        {
            _logger.LogWarning(new InvalidOperationException("HTTP 500"), "Liga {Name} nicht geladen", "Testliga");
            _logger.LogInformation("fertig");
        });

        var status = StatusOf("Selten");
        Assert.Equal(JobOutcome.Warning, status.LastOutcome);
        Assert.Equal("Liga Testliga nicht geladen (HTTP 500)", status.LastProblem);
        Assert.Null(status.LastSucceededAt);
    }

    [Fact]
    public async Task Exception_IsRecordedAndPassedOn()
    {
        await Assert.ThrowsAsync<DbUpdateException>(() => RunAsync("Selten", () =>
            throw new DbUpdateException("See the inner exception for details.", new InvalidOperationException("Verbindung weg"))));

        var status = StatusOf("Selten");
        Assert.Equal((JobOutcome.Failed, "Abgebrochen: Verbindung weg"), (status.LastOutcome, status.LastMessage));
        Assert.Null(status.RunningSince);
    }

    [Fact]
    public async Task Shutdown_IsNotAFailure()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => _monitor.RunAsync(
            "Selten", null, () => Task.FromException(new OperationCanceledException()), cancellation.Token));

        var changes = _monitor.TakeChanges();
        Assert.Empty(changes.Runs);
        Assert.Null(changes.Statuses.Single(status => status.JobName == "Selten").RunningSince);
    }

    [Fact]
    public async Task FrequentJobs_ShareOneRowPerHourAndOutcome()
    {
        for (var i = 0; i < 3; i++)
        {
            await RunAsync("Oft", () => { });
            _time.Advance(TimeSpan.FromMinutes(1));
        }

        await RunAsync("Oft", () => _logger.LogWarning("Aussetzer"));
        _time.Advance(TimeSpan.FromHours(1));
        await RunAsync("Oft", () => { });

        var runs = _monitor.TakeChanges().Runs;
        Assert.Equal(
            [(JobOutcome.Succeeded, 3), (JobOutcome.Warning, 1), (JobOutcome.Succeeded, 1)], runs.Select(run => (run.Outcome, run.RunCount)));
        Assert.Equal(TimeSpan.FromMinutes(2), runs[0].LastStartedAt - runs[0].StartedAt);
    }

    [Fact]
    public async Task GroupedRow_KeepsCountingAfterItWasSaved()
    {
        await RunAsync("Oft", () => { });
        var first = Assert.Single(_monitor.TakeChanges().Runs);
        await RunAsync("Oft", () => { });
        var second = Assert.Single(_monitor.TakeChanges().Runs);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal((1, 2), (first.RunCount, second.RunCount));
        Assert.Empty(_monitor.TakeChanges().Runs);
    }

    [Fact]
    public async Task PutBack_DoesNotReplaceNewerNumbers()
    {
        await RunAsync("Oft", () => { });
        var notSaved = _monitor.TakeChanges();
        await RunAsync("Oft", () => { });
        _monitor.PutBack(notSaved);

        var changes = _monitor.TakeChanges();
        Assert.Equal(2, Assert.Single(changes.Runs).RunCount);
        Assert.Contains(changes.Statuses, status => status.JobName == "Oft");
    }

    [Fact]
    public async Task Restore_OnlyFillsWhatHasNotRunSince()
    {
        var before = _time.GetUtcNow().AddDays(-1);
        await RunAsync("Oft", () => { });
        _monitor.Restore(
        [
            new JobStatus { JobName = "Oft", LastStartedAt = before, LastOutcome = JobOutcome.Failed, LastMessage = "alt", LastProblemAt = before, LastProblem = "alt" },
            new JobStatus { JobName = "Selten", LastStartedAt = before, LastOutcome = JobOutcome.Failed, LastMessage = "alt" },
            new JobStatus { JobName = "Abgeschafft", LastStartedAt = before },
        ]);

        var statuses = _monitor.TakeChanges().Statuses.ToDictionary(status => status.JobName);
        Assert.Equal((JobOutcome.Succeeded, _time.GetUtcNow(), "alt"), (statuses["Oft"].LastOutcome, statuses["Oft"].LastStartedAt, statuses["Oft"].LastProblem));
        Assert.Equal((JobOutcome.Failed, before, "alt"), (statuses["Selten"].LastOutcome, statuses["Selten"].LastStartedAt, statuses["Selten"].LastMessage));
        Assert.DoesNotContain("Abgeschafft", statuses.Keys);
    }

    [Fact]
    public async Task MessagesAfterTheRun_AreIgnored()
    {
        // Hintergrundaufgaben tragen den Kontext des Jobs weiter, der sie angestoßen hat.
        var late = new TaskCompletionSource();
        Task? background = null;
        await RunAsync("Selten", () => background = Task.Run(async () =>
        {
            await late.Task;
            _logger.LogError("Hub-Verbindung verloren");
        }));
        _monitor.TakeChanges();
        late.SetResult();
        await background!;

        Assert.Empty(_monitor.TakeChanges().Runs);
        // Außerhalb eines Laufs zählt eine Meldung auch nicht.
        _logger.LogError("Ohne Job");
        Assert.Empty(_monitor.TakeChanges().Statuses);
    }

    [Theory]
    [InlineData("GET https://api.example.com/odds?apiKey=0123456789&regions=eu fehlgeschlagen", "GET https://api.example.com/odds?… fehlgeschlagen")]
    [InlineData("Token 0123456789abcdef0123456789abcdef abgelehnt", "Token … abgelehnt")]
    [InlineData("Konto max.muster+kb@example.com gesperrt", "Konto <E-Mail> gesperrt")]
    [InlineData("Kickbase-Healthcheck: 2 Konto/Konten geprüft.", "Kickbase-Healthcheck: 2 Konto/Konten geprüft.")]
    public void LogText_RemovesSecrets(string text, string expected) => Assert.Equal(expected, LogText.Clean(text, 200));

    [Fact]
    public void LogText_CutsLongTexts() => Assert.Equal("Fehler…", LogText.Clean("Fehler beim Laden", 8));

    private Task RunAsync(string job, Action work) => _monitor.RunAsync(job, null, () =>
    {
        work();
        return Task.CompletedTask;
    }, CancellationToken.None);

    private JobStatus StatusOf(string job) => _monitor.TakeChanges().Statuses.Single(status => status.JobName == job);
}
