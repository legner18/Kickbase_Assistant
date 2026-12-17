using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Players;
using Microsoft.AspNetCore.Mvc;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Eigene Aufstellung lesen und bei Kickbase speichern (Phase 4, docs/phase4-schnittstelle.md).
/// Der reine Vorschlag ohne Kickbase-Zugriff bleibt in <see cref="LineupController"/>.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/lineup")]
[ActiveLeagueMember]
[MarketActionError]
public class MyLineupController(LineupService lineupService) : ControllerBase
{
    public record SaveRequest(string? Formation, IReadOnlyList<string>? PlayerIds);

    [HttpGet]
    public async Task<ActionResult<LineupView>> Get(string leagueId, CancellationToken ct) =>
        await lineupService.GetAsync(leagueId, User.UserId(), ct);

    [HttpPut]
    public async Task<ActionResult<LineupView>> Save(string leagueId, SaveRequest request, CancellationToken ct) =>
        await lineupService.SaveAsync(leagueId, User.UserId(), request.Formation, request.PlayerIds, ct);
}
