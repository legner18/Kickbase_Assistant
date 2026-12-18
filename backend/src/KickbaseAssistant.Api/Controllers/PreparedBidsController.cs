using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Market;
using Microsoft.AspNetCore.Mvc;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Vorbereitete Gebote (Phase 4, docs/phase4-schnittstelle.md): in Ruhe anlegen, gesammelt
/// abschicken. Abgeschickt wird nur über <c>send</c> - nie von einem Job.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/prepared-bids")]
[ActiveLeagueMember]
[MarketActionError]
public class PreparedBidsController(PreparedBidService preparedBids) : ControllerBase
{
    public record SaveRequest(string? PlayerId, long Price);

    public record PriceRequest(long Price);

    public record SendRequest(IReadOnlyList<long>? Ids);

    [HttpGet]
    public async Task<ActionResult<PreparedBidList>> Get(string leagueId, CancellationToken ct) =>
        await preparedBids.GetAsync(leagueId, User.UserId(), ct);

    [HttpPost]
    public async Task<ActionResult<PreparedBidList>> Save(string leagueId, SaveRequest request, CancellationToken ct) =>
        await preparedBids.SaveAsync(leagueId, User.UserId(), request.PlayerId, MarketActionsController.ToPrice(request.Price), ct);

    [HttpPut("{id:long}")]
    public async Task<ActionResult<PreparedBidList>> UpdatePrice(string leagueId, long id, PriceRequest request, CancellationToken ct) =>
        await preparedBids.UpdatePriceAsync(leagueId, User.UserId(), id, MarketActionsController.ToPrice(request.Price), ct);

    [HttpDelete("{id:long}")]
    public async Task<ActionResult<PreparedBidList>> Delete(string leagueId, long id, CancellationToken ct) =>
        await preparedBids.DeleteAsync(leagueId, User.UserId(), id, ct);

    [HttpPost("send")]
    public async Task<ActionResult<PreparedBidSendResponse>> Send(string leagueId, SendRequest? request, CancellationToken ct) =>
        await preparedBids.SendAsync(leagueId, User.UserId(), request?.Ids, ct);
}
