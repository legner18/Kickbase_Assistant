using System.Net.Http.Json;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Monitoring;
using KickbaseAssistant.Domain.Users;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Monitoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KickbaseAssistant.Api.Tests;

[Collection(ApiCollection.Name)]
public class AdminMonitoringTests(ApiFixture api)
{
    [DatabaseFact]
    public async Task Users_ShowLoginStateAndDevices_PendingFirst()
    {
        var users = await GetAsync<List<AdminController.AdminUserInfo>>("/api/admin/users");

        Assert.Equal([ApiFixture.PendingId, ApiFixture.AdminId, ApiFixture.MemberId], users.Select(user => user.Id));
        Assert.Equal(
            [KickbaseLoginState.Paused, KickbaseLoginState.Ok, KickbaseLoginState.Failed], users.Select(user => user.KickbaseLogin));
        var admin = users[1];
        Assert.Equal("Chrome unter Windows", Assert.Single(admin.Sessions).DeviceName);
        Assert.NotNull(admin.LastActiveAt);
        // Nur der Liga-Transfer-Alarm ist ab Werk aus.
        var push = Assert.Single(admin.PushDevices);
        Assert.Equal(push.AlertsTotal - 1, push.AlertsEnabled);
    }

    [DatabaseFact]
    public async Task Data_ShowsWhatIsMissingOrOutdated()
    {
        var overview = await GetAsync<DataOverview>("/api/admin/data");

        var admin = LeagueItems(overview, ApiFixture.AdminId);
        Assert.Equal((3, DataState.Ok), (admin["squad"].Count, admin["squad"].State));
        Assert.Equal((3, DataState.Ok), (admin["marketValues"].Count, admin["marketValues"].State));
        Assert.Equal(DataState.Ok, admin["balance"].State);
        Assert.Equal(DataState.Missing, admin["squadScores"].State);
        Assert.Equal(DataState.Info, admin["preparedBids"].State);

        var member = LeagueItems(overview, ApiFixture.MemberId);
        Assert.Equal((0, DataState.Missing), (member["squad"].Count, member["squad"].State));
        Assert.Equal(DataState.Stale, member["balance"].State);

        var pending = overview.Users.Single(user => user.Id == ApiFixture.PendingId);
        Assert.NotNull(pending.Note);
        Assert.All(pending.Items, item => Assert.Equal(DataState.Info, item.State));

        var league = Assert.Single(overview.Leagues);
        Assert.Equal(["Anna Admin", "Max Mitglied"], league.Members);
        Assert.Equal(DataState.Missing, league.Items.Single(item => item.Key == "marketScan").State);
        Assert.Equal(DataState.Ok, overview.Shared.Single(item => item.Key == "marketValues").State);
    }

    /// <summary>Worker schreibt, Admin-Bereich liest: einmal durch die echte Datenbank, auch nach einem Neustart.</summary>
    [DatabaseFact]
    public async Task Jobs_ShowWhatTheWorkerRecorded()
    {
        var job = new MonitoredJob("TestJob", "Testlauf", "Nur im Test", "alle 5 Minuten", Grouped: true, DateTimeOffset.UtcNow.AddMinutes(5));
        var (monitor, calls, writer) = StartWorker(job);
        await monitor.RunAsync(job.Name, null, () => Task.CompletedTask, default);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => monitor.RunAsync(job.Name, null, () => throw new InvalidOperationException("Kaputt"), default));
        await monitor.RunAsync(job.Name, null, () => Task.CompletedTask, default);
        calls.Count(KickbaseCallResult.Succeeded);
        calls.Count(KickbaseCallResult.Failed, "HTTP 500: GET /v4/user/me");
        await writer.FlushAsync(default);

        calls.Count(KickbaseCallResult.Blocked, "HTTP 429: GET /v4/user/me");
        await writer.FlushAsync(default);

        var overview = await GetAsync<AdminJobsController.JobsOverview>("/api/admin/jobs");
        Assert.Equal(AdminJobsController.WorkerState.Running, overview.Worker.State);
        Assert.Equal(KickbaseState.Blocked, overview.Kickbase.State);
        Assert.Equal(24, overview.Kickbase.Hours.Count);
        Assert.Equal((3, 1, 1), (overview.Kickbase.Hours.Sum(h => h.Calls), overview.Kickbase.Hours.Sum(h => h.Failed), overview.Kickbase.Hours.Sum(h => h.Blocked)));
        var shown = Assert.Single(overview.Jobs);
        Assert.Equal(("Testlauf", "alle 5 Minuten", AdminJobsController.JobState.Ok), (shown.Label, shown.Schedule, shown.State));
        Assert.Contains("Kaputt", shown.LastProblem);
        Assert.NotNull(shown.NextRunAt);

        var runs = await GetAsync<List<JobRun>>("/api/admin/jobs/TestJob/runs");
        Assert.Equal([(JobOutcome.Succeeded, 2), (JobOutcome.Failed, 1)], runs.Select(run => (run.Outcome, run.RunCount)));

        // Neustart: der Stand bleibt, weggefallene Jobs verschwinden.
        var (_, _, restarted) = StartWorker(job with { Label = "Umbenannt" });
        await restarted.FlushAsync(default);
        var after = Assert.Single((await GetAsync<AdminJobsController.JobsOverview>("/api/admin/jobs")).Jobs);
        Assert.Equal(("Umbenannt", AdminJobsController.JobState.Ok), (after.Label, after.State));
        Assert.Contains("Kaputt", after.LastProblem);

        var (_, _, replaced) = StartWorker(job with { Name = "AndererJob" });
        await replaced.FlushAsync(default);
        Assert.Equal("AndererJob", Assert.Single((await GetAsync<AdminJobsController.JobsOverview>("/api/admin/jobs")).Jobs).Name);
    }

    private (JobMonitor Monitor, KickbaseCallCounter Calls, MonitoringWriter Writer) StartWorker(MonitoredJob job)
    {
        var monitor = new JobMonitor(TimeProvider.System);
        monitor.Register([job]);
        var calls = new KickbaseCallCounter(TimeProvider.System);
        return (monitor, calls, new MonitoringWriter(
            api.Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new MonitoringSource(ServiceHeartbeat.Worker), calls, TimeProvider.System, NullLogger<MonitoringWriter>.Instance, monitor));
    }

    private static Dictionary<string, DataItem> LeagueItems(DataOverview overview, string userId) =>
        Assert.Single(overview.Users.Single(user => user.Id == userId).Leagues).Items.ToDictionary(item => item.Key);

    private async Task<T> GetAsync<T>(string url)
    {
        using var client = api.ClientWith(api.AdminToken);
        return (await client.GetFromJsonAsync<T>(url, ApiFixture.Json))!;
    }
}
