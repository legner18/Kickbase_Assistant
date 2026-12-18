using KickbaseAssistant.Api.Auth;
using KickbaseAssistant.Infrastructure.Market;
using Microsoft.AspNetCore.Mvc;

namespace KickbaseAssistant.Api.Controllers;

/// <summary>
/// Aktionen auf dem Transfermarkt (Phase 4, docs/phase4-schnittstelle.md). Jede Antwort ist der
/// frisch von Kickbase gelesene Stand des Spielers. Die App ruft schreibende Routen erst nach einer
/// Bestätigung mit Spieler und Betrag auf.
/// </summary>
[ApiController]
[Route("api/leagues/{leagueId}/market/{playerId}")]
[ActiveLeagueMember]
[MarketActionError]
public class MarketActionsController(MarketActionService marketActions) : ControllerBase
{
    public record PriceRequest(long Price);

    [HttpGet("state")]
    public async Task<ActionResult<MarketPlayerState>> GetState(string leagueId, string playerId, CancellationToken ct) =>
        await marketActions.GetStateAsync(leagueId, User.UserId(), playerId, ct);

    [HttpPost("offer")]
    public async Task<ActionResult<MarketPlayerState>> PlaceOffer(string leagueId, string playerId, PriceRequest request, CancellationToken ct) =>
        await marketActions.PlaceOfferAsync(leagueId, User.UserId(), playerId, ToPrice(request.Price), ct);

    [HttpDelete("offer")]
    public async Task<ActionResult<MarketPlayerState>> WithdrawOffer(string leagueId, string playerId, CancellationToken ct) =>
        await marketActions.WithdrawOfferAsync(leagueId, User.UserId(), playerId, ct);

    [HttpPost("listing")]
    public async Task<ActionResult<MarketPlayerState>> ListPlayer(string leagueId, string playerId, PriceRequest request, CancellationToken ct) =>
        await marketActions.ListPlayerAsync(leagueId, User.UserId(), playerId, ToPrice(request.Price), ct);

    [HttpDelete("listing")]
    public async Task<ActionResult<MarketPlayerState>> RemoveListing(string leagueId, string playerId, CancellationToken ct) =>
        await marketActions.RemoveListingAsync(leagueId, User.UserId(), playerId, ct);

    [HttpPost("offers/{offerId}/accept")]
    public async Task<ActionResult<MarketPlayerState>> AcceptOffer(string leagueId, string playerId, string offerId, CancellationToken ct) =>
        await marketActions.AcceptOfferAsync(leagueId, User.UserId(), playerId, offerId, ct);

    [HttpPost("offers/{offerId}/decline")]
    public async Task<ActionResult<MarketPlayerState>> DeclineOffer(string leagueId, string playerId, string offerId, CancellationToken ct) =>
        await marketActions.DeclineOfferAsync(leagueId, User.UserId(), playerId, offerId, ct);

    /// <summary>Sofort an Kickbase verkaufen; price ist der Marktwert, den der Benutzer bestätigt hat.</summary>
    [HttpPost("sell")]
    public async Task<ActionResult<MarketPlayerState>> SellToKickbase(string leagueId, string playerId, PriceRequest request, CancellationToken ct) =>
        await marketActions.SellToKickbaseAsync(leagueId, User.UserId(), playerId, ToPrice(request.Price), ct);

    /// <summary>Kickbase rechnet mit ganzen Euro bis int.MaxValue.</summary>
    internal static int ToPrice(long price) => price switch
    {
        <= 0 => throw new MarketActionException(400, "Der Betrag muss größer als 0 sein."),
        > int.MaxValue => throw new MarketActionException(400, "Der Betrag ist zu groß."),
        _ => (int)price,
    };
}
