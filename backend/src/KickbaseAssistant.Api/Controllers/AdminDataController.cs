using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Monitoring;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>Welche Daten für welchen Benutzer und welche Liga da sind. Nur für Admins.</summary>
[ApiController]
[Route("api/admin/data")]
[Authorize(Policy = SessionAuthDefaults.AdminPolicy)]
public class AdminDataController(DataOverviewService dataOverviewService) : ControllerBase
{
    [HttpGet]
    public Task<DataOverview> Get(CancellationToken ct) => dataOverviewService.LoadAsync(ct);
}
