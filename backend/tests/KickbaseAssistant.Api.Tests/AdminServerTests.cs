using System.Net;
using System.Net.Http.Json;
using KickbaseAssistant.Api.Controllers;
using KickbaseAssistant.Domain.Monitoring;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Tests;

[Collection(ApiCollection.Name)]
public class AdminServerTests(ApiFixture api)
{
    [DatabaseFact]
    public async Task History_IsGroupedAndKeepsGaps()
    {
        var hour = DateTimeOffset.UtcNow.AddHours(-3);
        hour = new DateTimeOffset(hour.Year, hour.Month, hour.Day, hour.Hour, 0, 0, TimeSpan.Zero);
        await using (var dbContext = api.CreateDbContext())
        {
            await dbContext.ServerSamples.ExecuteDeleteAsync();
            // Zwei Minuten im ersten Abschnitt, eine im dritten, dazwischen nichts.
            dbContext.ServerSamples.AddRange(Sample(hour, cpu: 10, peak: 40), Sample(hour.AddMinutes(4), cpu: 20, peak: 90), Sample(hour.AddMinutes(10), cpu: 5, peak: 5));
            await dbContext.SaveChangesAsync();
        }

        var overview = await GetAsync(24);

        Assert.Equal(5, overview.HistoryStepMinutes);
        var history = overview.History.Where(point => point.Time < hour.AddHours(1)).ToList();
        Assert.Equal([hour, hour.AddMinutes(10)], history.Select(point => point.Time));
        Assert.Equal((15, 90, 25, 60, 100, 50), (
            history[0].CpuPercent, history[0].CpuPeakPercent, history[0].MemoryPercent, history[0].DiskPercent,
            history[0].NetworkReceivedPerSecond, history[0].NetworkSentPerSecond));
        Assert.Equal(60, (await GetAsync(336)).HistoryStepMinutes);
    }

    [DatabaseFact]
    public async Task Overview_ShowsServerAndDatabase()
    {
        var overview = await GetAsync(1);

        Assert.True(overview.Available);
        Assert.True(overview.Host!.Cores > 0);
        Assert.NotNull(overview.Host.StartedAt);
        Assert.Contains(overview.Disks, disk => disk.Mount == "/" && disk.UsedBytes > 0 && disk.TotalBytes > disk.UsedBytes);
        Assert.True(overview.Database.SizeBytes > 0);
        Assert.InRange(overview.Database.Connections, 1, overview.Database.MaxConnections);
    }

    [DatabaseFact]
    public async Task OtherPeriods_AreRefused()
    {
        using var client = api.ClientWith(api.AdminToken);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/admin/server?hours=100000")).StatusCode);
    }

    private static ServerSample Sample(DateTimeOffset minute, double cpu, double peak) => new()
    {
        Minute = minute, CpuPercent = cpu, CpuPeakPercent = peak, MemoryUsedBytes = 1000, MemoryTotalBytes = 4000,
        DiskUsedBytes = 60, DiskTotalBytes = 100, NetworkReceivedBytes = 6000, NetworkSentBytes = 3000,
    };

    private async Task<AdminServerController.ServerOverview> GetAsync(int hours)
    {
        using var client = api.ClientWith(api.AdminToken);
        return (await client.GetFromJsonAsync<AdminServerController.ServerOverview>($"/api/admin/server?hours={hours}", ApiFixture.Json))!;
    }
}
