using KickbaseAssistant.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace KickbaseAssistant.Api.Auth;

/// <summary>
/// Jede Aktion mit einem Argument <c>leagueId</c> (Route oder Query) ist nur für Benutzer erreichbar,
/// die in der Liga spielen oder gespielt haben - sonst 404, als gäbe es die Liga nicht.
/// </summary>
public class LeagueAccessFilter(AppDbContext dbContext) : IAsyncActionFilter
{
    public const string ArgumentName = "leagueId";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionArguments.TryGetValue(ArgumentName, out var value) && value is string leagueId && leagueId.Length > 0)
        {
            var user = context.HttpContext.User;
            var userId = user.FindFirst(SessionAuthDefaults.UserIdClaim)?.Value;
            var allowed = userId is not null && await dbContext.LeagueMembers
                .AnyAsync(m => m.LeagueId == leagueId && m.UserId == userId, context.HttpContext.RequestAborted);
            if (!allowed)
            {
                context.Result = new NotFoundResult();
                return;
            }
        }

        await next();
    }
}
