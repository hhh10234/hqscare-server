using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class PlantsController : ApiControllerBase
{
    [HttpPost("{id:guid}/status-changes")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatusAsync(
        [FromRoute] Guid id,
        [FromBody] ChangePlantStatusRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ChangePlantStatusCommand(
            id,
            request.NewStatus,
            request.EffectiveDate,
            request.Reason,
            request.ConfirmOpenTasks);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }
}
