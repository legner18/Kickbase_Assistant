using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Auth;

/// <summary>
/// Strenger als <see cref="LeagueAccessFilter"/>: Aktionen, die bei Kickbase schreiben (Phase 4),
/// gibt es nur für aktive Mitglieder der Liga - wer nicht mehr mitspielt, bekommt 404.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ActiveLeagueMemberAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionArguments.TryGetValue(LeagueAccessFilter.ArgumentName, out var value) && value is string leagueId)
        {
            var dbContext = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var userId = context.HttpContext.User.FindFirst(SessionAuthDefaults.UserIdClaim)?.Value;
            var active = userId is not null && await dbContext.LeagueMembers
                .AnyAsync(m => m.LeagueId == leagueId && m.UserId == userId && m.IsActive, context.HttpContext.RequestAborted);
            if (!active)
            {
                context.Result = new NotFoundObjectResult(new { error = "Du spielst in dieser Liga nicht (mehr) mit." });
                return;
            }
        }

        await next();
    }
}
