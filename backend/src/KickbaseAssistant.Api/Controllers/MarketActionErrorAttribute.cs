using KickbaseAssistant.Infrastructure.Market;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>Macht aus einer <see cref="MarketActionException"/> die Antwort <c>{ error }</c> mit ihrem Status.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class MarketActionErrorAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        if (context.Exception is MarketActionException ex)
        {
            context.Result = new ObjectResult(new { error = ex.Message }) { StatusCode = ex.StatusCode };
            context.ExceptionHandled = true;
        }
    }
}
