using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Application.Features.InputCoordination.Queries.GetMyInputDemands;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputDemands;
using HQSCare.Application.Features.InputCoordination.Queries.GetInputAllocations;
using HQSCare.Application.Features.InputCoordination.Commands.RegisterInputDemand;
using HQSCare.Application.Features.InputCoordination.Commands.UpdateInputDemand;
using HQSCare.Application.Features.InputCoordination.Commands.WithdrawInputDemand;
using HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/input-campaigns/{campaignId:guid}")]
public sealed class InputDemandsController : ApiControllerBase
{
    [HttpGet("my-demands", Name = "InputDemands_GetMinePaged")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(PaginatedList<InputDemandResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMinePagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? campaignItemId = null,
        [FromQuery] Guid? targetOrchardId = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetMyInputDemandsQuery(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId), ct));
    }

    [HttpGet("demands", Name = "InputDemands_GetPaged")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(PaginatedList<InputDemandResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? campaignItemId = null,
        [FromQuery] Guid? targetOrchardId = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetInputDemandsQuery(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId), ct));
    }

    [HttpGet("allocations", Name = "InputDemands_GetAllocationsPaged")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(PaginatedList<InputDemandResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAllocationsPagedAsync(
        [FromRoute] Guid campaignId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? campaignItemId = null,
        [FromQuery] Guid? targetOrchardId = null,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetInputAllocationsQuery(campaignId, pageNumber, pageSize, campaignItemId, targetOrchardId), ct));
    }

    [HttpPost("demands", Name = "InputDemands_Register")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(CoordinationResourceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RegisterAsync([FromRoute] Guid campaignId, [FromBody] RegisterDemandInput body, CancellationToken ct)
    {
        var result = await Sender.Send(new RegisterInputDemandCommand(campaignId, body), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return HandleCreatedResult(result, $"/api/input-campaigns/{campaignId}/my-demands?targetOrchardId={body.TargetOrchardId}&campaignItemId={body.CampaignItemId}");
    }

    [HttpPut("demands/{id:guid}", Name = "InputDemands_Update")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync([FromRoute] Guid campaignId, [FromRoute] Guid id, [FromBody] UpdateDemandInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new UpdateInputDemandCommand(campaignId, id, body), ct));
    }

    [HttpPost("demands/{id:guid}/withdraw", Name = "InputDemands_Withdraw")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> WithdrawAsync([FromRoute] Guid campaignId, [FromRoute] Guid id, [FromBody] WithdrawDemandInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new WithdrawInputDemandCommand(campaignId, id, body), ct));
    }

    [HttpPut("allocations", Name = "InputDemands_SetAllocations")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> SetAllocationsAsync([FromRoute] Guid campaignId, [FromBody] SetAllocationsInput body, CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new SetInputAllocationsCommand(campaignId, body), ct));
    }

}
