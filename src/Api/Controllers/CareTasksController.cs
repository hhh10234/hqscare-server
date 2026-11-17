using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;
using HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;
using HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/care-tasks")]
public sealed class CareTasksController : ApiControllerBase
{
    [HttpGet(Name = "CareTasks_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<CareTaskSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] Guid memberOrchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] CareTaskStatus? status = null,
        [FromQuery] CareTaskType? taskType = null,
        [FromQuery] Guid? zoneId = null,
        [FromQuery] Guid? cropSeasonId = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] bool isOverdueOnly = false,
        CancellationToken ct = default)
    {
        var query = new GetCareTasksPagedQuery(
            memberOrchardId,
            pageNumber,
            pageSize,
            status,
            taskType,
            zoneId,
            cropSeasonId,
            fromDate,
            toDate,
            isOverdueOnly);

        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}", Name = "CareTasks_GetById")]
    [ProducesResponseType(typeof(CareTaskDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        var query = new GetCareTaskByIdQuery(id);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPost(Name = "CareTasks_CreateRoutine")]
    [ProducesResponseType(typeof(CreateCareTaskResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRoutineAsync(
        [FromBody] CreateRoutineCareTaskRequestDto request,
        CancellationToken ct = default)
    {
        var command = new CreateRoutineCareTaskCommand(
            request.TargetScope,
            request.TargetZoneId,
            request.TargetRowId,
            request.TargetPlantId,
            request.SpecificPlantIds,
            request.ExecutionDate,
            request.ExecutionMethod,
            request.CropSeasonId,
            request.CropSeasonStageId,
            request.ExpectedCareId,
            request.WorkInstructions,
            request.Notes,
            request.PlannedResources);

        var result = await Sender.Send(command, ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        return CreatedAtRoute(
            "CareTasks_GetById",
            new { id = result.Value.Id },
            result.Value);
    }

    [HttpPut("{id:guid}/details", Name = "CareTasks_UpdateDetails")]
    [ProducesResponseType(typeof(UpdateCareTaskDetailsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateDetailsAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateCareTaskDetailsRequestDto request,
        CancellationToken ct = default)
    {
        var command = new UpdateCareTaskDetailsCommand(
            id,
            request.WorkInstructions,
            request.Notes,
            request.ExecutionMethod,
            request.PlannedResources,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPatch("{id:guid}/notes", Name = "CareTasks_UpdateNotes")]
    [ProducesResponseType(typeof(UpdateCareTaskNotesResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateNotesAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateCareTaskNotesRequestDto request,
        CancellationToken ct = default)
    {
        var command = new UpdateCareTaskNotesCommand(
            id,
            request.Notes,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPatch("{id:guid}/reschedule", Name = "CareTasks_Reschedule")]
    [ProducesResponseType(typeof(RescheduleCareTaskResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RescheduleAsync(
        [FromRoute] Guid id,
        [FromBody] RescheduleCareTaskRequestDto request,
        CancellationToken ct = default)
    {
        var command = new RescheduleCareTaskCommand(
            id,
            request.NewExecutionDate,
            request.Reason,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/cancel", Name = "CareTasks_Cancel")]
    [ProducesResponseType(typeof(CancelCareTaskResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(
        [FromRoute] Guid id,
        [FromBody] CancelCareTaskRequestDto request,
        CancellationToken ct = default)
    {
        var command = new CancelCareTaskCommand(
            id,
            request.CancellationReason,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    // The executed-task list is the entry point of the labor-cost screen (UC-074) and carries the owner's private cost state, so it shares the orchard-scoped absolute route with the labor-cost actions.
    [HttpGet("/api/orchards/{orchardId:guid}/care-tasks/executed", Name = "CareTasks_GetExecutedTasks")]
    [ProducesResponseType(typeof(PaginatedList<ExecutedCareTaskDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetExecutedTasksAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] CareTaskStatus? status = null,
        [FromQuery] bool? laborCostRecorded = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetExecutedCareTasksQuery(orchardId, status, laborCostRecorded, fromDate, toDate, pageNumber, pageSize);
        return HandleResult(await Sender.Send(query, ct));
    }

    // Labor cost is the orchard owner's private cost data (UC-074, GBR-63, GBR-102): the class role gate admits only Orchard Owners and the
    // handlers also check that the orchard belongs to the caller, answering 404 otherwise. These actions keep their orchard-scoped absolute
    // routes, published before the care-task management API, so existing clients keep working.
    [HttpGet("/api/orchards/{orchardId:guid}/care-tasks/{taskId:guid}/labor-cost", Name = "CareTasks_GetLaborCost")]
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

    [HttpPut("/api/orchards/{orchardId:guid}/care-tasks/{taskId:guid}/labor-cost", Name = "CareTasks_RecordLaborCost")]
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
