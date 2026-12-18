using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Database;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Lesender Blick in die Datenbank. Nur für Admins. Was gelesen werden darf, entscheidet die
/// Postgres-Rolle hinter <see cref="ReadOnlyDatabase"/>, nicht dieser Controller.
/// </summary>
[ApiController]
[Route("api/admin/database")]
[Authorize(Policy = SessionAuthDefaults.AdminPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ReadOnlyDatabaseErrors]
public class AdminDatabaseController(ReadOnlyDatabase database, ILogger<AdminDatabaseController> logger) : ControllerBase
{
    public record QueryRequest(string Sql);

    [HttpGet("tables")]
    public Task<DbOverview> Tables(CancellationToken ct) => database.GetOverviewAsync(ct);

    /// <summary>Inhalt einer Tabelle. POST nur wegen der Filter, geändert wird nichts.</summary>
    [HttpPost("tables/{name}/rows")]
    public async Task<ActionResult<DbRows>> Rows(string name, DbRowsRequest request, CancellationToken ct) =>
        await database.GetRowsAsync(name, request, ct) is { } rows ? rows : NotFound();

    /// <summary>Eigene SELECT-Abfrage.</summary>
    [HttpPost("query")]
    public async Task<DbQueryResult> Query(QueryRequest request, CancellationToken ct)
    {
        // Wer was abgefragt hat, soll sich später nachvollziehen lassen.
        logger.LogInformation("Datenbank-Abfrage von {Admin}: {Sql}", User.Identity?.Name, OneLine(request.Sql));
        return await database.QueryAsync(request.Sql, ct);
    }

    private static string OneLine(string sql)
    {
        var text = string.Join(' ', sql.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= 1000 ? text : text[..1000] + "…";
    }
}

/// <summary>Macht aus den Ausnahmen von <see cref="ReadOnlyDatabase"/> verständliche Antworten.</summary>
public sealed class ReadOnlyDatabaseErrorsAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        context.Result = context.Exception switch
        {
            ReadOnlyDatabaseUnavailableException ex => Result(StatusCodes.Status503ServiceUnavailable, new ProblemDetails { Detail = ex.Message }),
            ReadOnlyQueryException ex => Result(StatusCodes.Status400BadRequest, new ProblemDetails
            {
                Detail = ex.Message,
                Extensions = { ["hint"] = ex.Hint, ["position"] = ex.Position },
            }),
            _ => null,
        };
    }

    private static ObjectResult Result(int statusCode, ProblemDetails problem)
    {
        problem.Status = statusCode;
        return new ObjectResult(problem) { StatusCode = statusCode };
    }
}
