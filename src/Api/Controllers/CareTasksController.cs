using HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Labor cost is the orchard owner's private cost data (UC-074, GBR-63, GBR-102): only Orchard Owners pass the role gate, and every
// handler also checks that the orchard belongs to the caller, answering 404 otherwise. Workers have no account and cannot reach it.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/care-tasks")]
public sealed class CareTasksController : ApiControllerBase
{
    [HttpGet("{taskId:guid}/labor-cost", Name = "CareTasks_GetLaborCost")]
    [ProducesResponseType(typeof(TaskLaborCostDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLaborCostAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid taskId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetTaskLaborCostQuery(orchardId, taskId), ct));
    }

    [HttpPut("{taskId:guid}/labor-cost", Name = "CareTasks_RecordLaborCost")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> RecordLaborCostAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid taskId,
        [FromBody] RecordTaskLaborCostRequest request,
        CancellationToken ct)
    {
        var command = new RecordTaskLaborCostCommand(
            orchardId,
            taskId,
            request.TotalLaborCost,
            request.LaborCostNote,
            request.CorrectionReason,
            request.RowVersion);

        return HandleResult(await Sender.Send(command, ct));
    }
}
