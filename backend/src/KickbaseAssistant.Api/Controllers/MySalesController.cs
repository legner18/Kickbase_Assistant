using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Market;
using Microsoft.AspNetCore.Mvc;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Meine Spieler auf dem Transfermarkt mit allen Geboten darauf, live von Kickbase (höchstens 20 Sekunden
/// alt). Annehmen und Ablehnen stehen in <see cref="MarketActionsController"/>.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/my-sales")]
[ActiveLeagueMember]
[MarketActionError]
public class MySalesController(MarketActionService marketActions) : ControllerBase
{
    [HttpGet]
    public async Task<IReadOnlyList<MySale>> Get(string leagueId, CancellationToken ct) =>
        await marketActions.GetMySalesAsync(leagueId, User.UserId(), ct);
}
