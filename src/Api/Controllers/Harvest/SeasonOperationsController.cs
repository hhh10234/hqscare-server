using HQSCare.Application.Features.Operations.Queries.ReadSeasonOperation;
using HQSCare.Application.Features.Operations.Commands.RecordSeasonOperation;
using HQSCare.Application.Features.Operations.Contracts;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/crop-seasons/{cropSeasonId:guid}/operations")]
public sealed class SeasonOperationsController : ApiControllerBase
{
    [HttpGet(Name = "SeasonOperations_Read")]
    [ActionName("Read")]
    [ProducesResponseType(typeof(SeasonWorkspace), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ReadAsync([FromRoute] Guid cropSeasonId, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReadSeasonOperationQuery(cropSeasonId), ct));

    [HttpPost(Name = "SeasonOperations_Record")]
    [ActionName("Record")]
    [ProducesResponseType(typeof(OperationReceipt), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordAsync([FromRoute] Guid cropSeasonId, [FromBody] OperationInput input, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RecordSeasonOperationCommand(cropSeasonId, input), ct));
}
