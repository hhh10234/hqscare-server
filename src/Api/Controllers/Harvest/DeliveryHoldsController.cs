using HQSCare.Application.Features.DeliveryLots.Commands.DecideDeliveryHold;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryHolds;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/crop-seasons/{cropSeasonId:guid}/delivery-holds")]
public sealed class DeliveryHoldsController : ApiControllerBase
{
    [HttpGet(Name = "DeliveryHolds_Get")]
    [ActionName("Get")]
    [ProducesResponseType(typeof(IReadOnlyList<DeliveryHoldResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync([FromRoute] Guid cropSeasonId, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetDeliveryHoldsQuery(cropSeasonId), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost(Name = "DeliveryHolds_Decide")]
    [ActionName("Decide")]
    [ProducesResponseType(typeof(DeliveryHoldResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> DecideAsync(
        [FromRoute] Guid cropSeasonId, [FromBody] DeliveryHoldRequest request, CancellationToken ct) =>
        HandleResult(await Sender.Send(new DecideDeliveryHoldCommand(cropSeasonId, request), ct));
}
