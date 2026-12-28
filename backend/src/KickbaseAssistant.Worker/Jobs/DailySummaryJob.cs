using System.Globalization;
using System.Text;
using KickbaseAssistant.Domain.Notifications;
using KickbaseAssistant.Infrastructure.Data;
using KickbaseAssistant.Infrastructure.Notifications;
using KickbaseAssistant.Infrastructure.Users;
using KickbaseAssistant.Worker.Monitoring;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace KickbaseAssistant.Worker.Jobs;

/// <summary>
/// One consolidated daily push per user instead of only alert-triggered ones - a "what happened
/// today" digest, not another signal. Runs after the other evening jobs so today's
/// snapshots/alerts are already settled.
///
/// SellAlert isn't league-scoped, so the "new alerts today" count is reported once per user; the
/// squad-value movement is reported per league since squad composition differs per league.
/// </summary>
[JobInfo("Tageszusammenfassung", "Schickt abends eine Übersicht als Push.", MissedRun = MissedRun.SameDay)]
public class DailySummaryJob(
    AlertPushService alertPushService,
    AppDbContext dbContext,
    ILogger<DailySummaryJob> logger) : IJob
{
    private const int TopMoversPerLeague = 3;

    public async Task Execute(IJobExecutionContext context)
    {
        var ct = context.CancellationToken;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var todayStart = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var members = await dbContext.SyncMembersAsync(ct);
        foreach (var userMembers in members.GroupBy(m => m.UserId))
        {
            var userId = userMembers.Key;
            var newAlertsToday = await dbContext.SellAlerts
                .CountAsync(a => a.UserId == userId && a.CreatedAt >= todayStart && a.CreatedAt < todayStart.AddDays(1), ct);

            var body = new StringBuilder();
            body.AppendLine(newAlertsToday > 0
                ? $"{newAlertsToday} neue(r) Verkaufs-Alarm(e) heute."
                : "Keine neuen Verkaufs-Alarme heute.");

            foreach (var league in userMembers.Select(m => m.League))
            {
                var ownPlayerIds = await dbContext.SquadMemberships
                    .Where(m => m.LeagueId == league.Id && m.ManagerId == userId)
                    .Select(m => m.PlayerId)
                    .ToListAsync(ct);

                var todaysChanges = await dbContext.MarketValueSnapshots
                    .Where(s => ownPlayerIds.Contains(s.PlayerId) && s.Date == today)
                    .Select(s => new { s.PlayerId, s.MarketValueChange, PlayerName = s.Player!.Name })
                    .ToListAsync(ct);

                body.AppendLine();
                body.AppendLine($"{league.Name}:");

                if (todaysChanges.Count == 0)
                {
                    body.AppendLine("Noch keine Marktwert-Daten für heute.");
                    continue;
                }

                var total = todaysChanges.Sum(c => c.MarketValueChange);
                body.AppendLine($"Kaderwert {Change(total)} heute");

                var top = todaysChanges.Where(c => c.MarketValueChange > 0).OrderByDescending(c => c.MarketValueChange).Take(TopMoversPerLeague);
                foreach (var mover in top)
                {
                    body.AppendLine($"  + {mover.PlayerName}: {Change(mover.MarketValueChange)}");
                }

                var flop = todaysChanges.Where(c => c.MarketValueChange < 0).OrderBy(c => c.MarketValueChange).Take(TopMoversPerLeague);
                foreach (var mover in flop)
                {
                    body.AppendLine($"  - {mover.PlayerName}: {Change(mover.MarketValueChange)}");
                }
            }

            await alertPushService.SendAsync(
                userId: userId,
                kind: AlertKind.DailySummary,
                title: "Tages-Update 📊",
                message: body.ToString().TrimEnd(),
                tags: "bar_chart",
                route: "",
                ct: ct);
        }

        logger.LogInformation("Tages-Zusammenfassung fertig: {UserCount} Benutzer.", members.Select(m => m.UserId).Distinct().Count());
    }

    /// <summary>"+1.234.567 €" - mit deutschen Tausenderpunkten, egal welche Sprache der Server hat.</summary>
    private static string Change(long value) => value.ToString("+#,0 €;-#,0 €;0 €", CultureInfo.GetCultureInfo("de-DE"));
}
