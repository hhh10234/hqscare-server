using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.Commands.RecordTaskLaborCost;
using HQSCare.Application.Features.CareTasks.Commands.RequestCareTaskRework;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using HQSCare.Application.Features.CareTasks.Commands.ScheduleCareTask;
using HQSCare.Application.Features.CareTasks.Commands.StartCareTask;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskNotes;
using HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;
using HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskById;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTaskProgressUpdates;
using HQSCare.Application.Features.CareTasks.Queries.GetCareTasksPaged;
using HQSCare.Application.Features.CareTasks.Queries.GetExecutedCareTasks;
using HQSCare.Application.Features.CareTasks.Queries.GetTaskLaborCost;
using HQSCare.Application.Features.WorkerPortal.Commands.ApproveWorkerRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerInvitation;
using HQSCare.Application.Features.WorkerPortal.Commands.DenyWorkerRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.ReserveWorkerRejoinAdmission;
using HQSCare.Application.Features.WorkerPortal.Commands.RevokeWorkerInvitation;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinRequests;
using HQSCare.Application.Features.WorkerPortal.Queries.GetOwnerRejoinTaskRowVersion;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerInvitation;
using HQSCare.Domain.Common;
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
    [ProducesResponseType(typeof(PaginatedList<CareTaskSummaryResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(CareTaskDetailResponse), StatusCodes.Status200OK)]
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

    [HttpGet("{id:guid}/progress-updates", Name = "CareTasks_GetProgressUpdates")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(PaginatedList<CareTaskProgressUpdateResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProgressUpdatesAsync(
        [FromRoute] Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 12,
        CancellationToken ct = default)
    {
        var result = await Sender.Send(new GetCareTaskProgressUpdatesQuery(id, pageNumber, pageSize), ct);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}/photos/{photoId:guid}", Name = "CareTasks_GetPhoto")]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPhotoAsync(
        [FromRoute] Guid id,
        [FromRoute] Guid photoId,
        CancellationToken ct = default)
    {
        var query = new GetCareTaskPhotoQuery(id, photoId);
        var result = await Sender.Send(query, ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        var dto = result.Value;
        return await InlinePhotoResult.CreateAsync(Response, dto.ContentStream, dto.ContentType, dto.FileName,
            "private, no-transform, max-age=86400");
    }

    [HttpPost(Name = "CareTasks_CreateRoutine")]
    [ProducesResponseType(typeof(CreateCareTaskResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRoutineAsync(
        [FromBody] CreateRoutineCareTaskRequest request,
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

    [HttpPut("{id:guid}/schedule", Name = "CareTasks_Schedule")]
    [ProducesResponseType(typeof(CreateCareTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ScheduleAsync(
        [FromRoute] Guid id,
        [FromBody] ScheduleCareTaskRequest request,
        CancellationToken ct = default)
    {
        var command = new ScheduleCareTaskCommand(id, request.RowVersion, request.ExecutionDate, request.TargetScope,
            request.ExecutionMethod, request.TargetZoneId, request.TargetRowId, request.TargetPlantId, request.SpecificPlantIds,
            request.WorkInstructions, request.Notes, request.PlannedResources);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPut("{id:guid}/details", Name = "CareTasks_UpdateDetails")]
    [ProducesResponseType(typeof(UpdateCareTaskDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateDetailsAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateCareTaskDetailsRequest request,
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
    [ProducesResponseType(typeof(UpdateCareTaskNotesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateNotesAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateCareTaskNotesRequest request,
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
    [ProducesResponseType(typeof(RescheduleCareTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RescheduleAsync(
        [FromRoute] Guid id,
        [FromBody] RescheduleCareTaskRequest request,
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
    [ProducesResponseType(typeof(CancelCareTaskResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(
        [FromRoute] Guid id,
        [FromBody] CancelCareTaskRequest request,
        CancellationToken ct = default)
    {
        var command = new CancelCareTaskCommand(
            id,
            request.CancellationReason,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/start", Name = "CareTasks_Start")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(CareTaskActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> StartAsync(
        [FromRoute] Guid id,
        [FromBody] StartCareTaskRequest request,
        CancellationToken ct = default)
    {
        var command = new StartCareTaskCommand(id, request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/photos", Name = "CareTasks_UploadPhoto")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [DisableFormValueModelBinding]
    [ProducesResponseType(typeof(AttachmentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(AttachmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status507InsufficientStorage)]
    public async Task<IActionResult> UploadPhotoAsync(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        if (Request.ContentLength > MultipartRequestExtensions.MaxEnvelopeBytes)
        {
            return CreatePayloadTooLargeProblem();
        }

        var streamSourceResult = Request.CreatePhotoMultipartStreamSource();
        if (streamSourceResult.IsFailure)
        {
            return HandleResult(Result.Failure(streamSourceResult.Error));
        }

        var idempotencyKey = Request.Headers.TryGetValue("Idempotency-Key", out var idemValues)
            ? idemValues.FirstOrDefault()
            : null;

        try
        {
            var command = new UploadCareTaskPhotoCommand(id, streamSourceResult.Value, idempotencyKey);
            var result = await Sender.Send(command, ct);
            if (result.IsFailure)
            {
                return HandleResult(result);
            }

            var uploadResult = result.Value;
            if (uploadResult.IsIdempotentReplay)
            {
                return Ok(uploadResult.Attachment);
            }

            var locationUri = $"/api/care-tasks/{id}/photos/{uploadResult.Attachment.Id}";
            return Created(locationUri, uploadResult.Attachment);
        }
        catch (MultipartEnvelopeTooLargeException)
        {
            return CreatePayloadTooLargeProblem();
        }
    }

    [HttpPost("{id:guid}/complete", Name = "CareTasks_Complete")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(CareTaskActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CompleteAsync(
        [FromRoute] Guid id,
        [FromBody] CompleteCareTaskRequest request,
        CancellationToken ct = default)
    {
        var command = new CompleteCareTaskCommand(
            id,
            request.PhotoAttachmentIds,
            request.CompletionNotes,
            request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/rework", Name = "CareTasks_Rework")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(CareTaskActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReworkAsync(
        [FromRoute] Guid id,
        [FromBody] RequestCareTaskReworkRequest request,
        CancellationToken ct = default)
    {
        var command = new RequestCareTaskReworkCommand(id, request.ReworkReason, request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpPost("{id:guid}/verify", Name = "CareTasks_Verify")]
    [Authorize(Roles = Roles.OrchardOwner)]
    [ProducesResponseType(typeof(CareTaskActionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifyAsync(
        [FromRoute] Guid id,
        [FromBody] VerifyCareTaskRequest request,
        CancellationToken ct = default)
    {
        var command = new VerifyCareTaskCommand(
            id,
            request.ResourceVerifications,
            request.ActualVerifiedDate,
            request.TotalLaborCost,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    // The executed-task list is the entry point of the labor-cost screen (UC-074) and carries the owner's private cost state, so it shares the orchard-scoped absolute route with the labor-cost actions.
    [HttpGet("/api/orchards/{orchardId:guid}/care-tasks/executed", Name = "CareTasks_GetExecutedTasks")]
    [ProducesResponseType(typeof(PaginatedList<ExecutedCareTaskResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(TaskLaborCostResponse), StatusCodes.Status200OK)]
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

    [HttpPost("{id}/worker-invitation", Name = "CareTasks_CreateOrReturnWorkerInvitation")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["rowVersion"])]
    [ProducesResponseType(typeof(WorkerInvitationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(WorkerInvitationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateOrReturnWorkerInvitationAsync(
        Guid id,
        [FromBody] WorkerInvitationActionRequest request,
        CancellationToken ct)
    {
        var result = await Sender.Send(new CreateWorkerInvitationCommand(id, request.RowVersion ?? string.Empty), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        return result.Value.IsNewlyCreated
            ? CreatedAtRoute("CareTasks_GetWorkerInvitation", new { id }, result.Value.Invitation)
            : Ok(result.Value.Invitation);
    }

    [HttpGet("{id}/worker-invitation", Name = "CareTasks_GetWorkerInvitation")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerInvitationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetWorkerInvitationAsync(
        Guid id,
        CancellationToken ct)
    {
        var result = await Sender.Send(new GetWorkerInvitationQuery(id), ct);
        return HandleResult(result);
    }

    [HttpPost("{id}/worker-invitation/revoke", Name = "CareTasks_RevokeWorkerInvitation")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["rowVersion"])]
    [ProducesResponseType(typeof(RevokeWorkerInvitationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RevokeWorkerInvitationAsync(
        Guid id,
        [FromBody] WorkerInvitationActionRequest request,
        CancellationToken ct)
    {
        var result = await Sender.Send(new RevokeWorkerInvitationCommand(id, request.RowVersion ?? string.Empty), ct);
        return HandleResult(result);
    }

    [HttpGet("{id}/worker-rejoin-requests", Name = "CareTasks_GetWorkerRejoinRequests")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(PaginatedList<WorkerRejoinRequestItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetWorkerRejoinRequestsAsync(
        Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await Sender.Send(new GetOwnerRejoinRequestsQuery(id, pageNumber, pageSize), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        var taskRowVersion = result.Value.Items.Count > 0
            ? result.Value.Items[0].TaskRowVersion
            : (await Sender.Send(new GetOwnerRejoinTaskRowVersionQuery(id), ct)).Value;

        Response.Headers["X-Task-RowVersion"] = taskRowVersion;
        return Ok(result.Value);
    }

    [HttpPost("{id}/worker-rejoin-requests/{requestId}/approve", Name = "CareTasks_ApproveWorkerRejoinRequest")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["requestRowVersion", "taskRowVersion", "selectedWorkerId"])]
    [ProducesResponseType(typeof(WorkerRejoinDecisionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ApproveWorkerRejoinRequestAsync(
        Guid id,
        Guid requestId,
        [FromBody] ApproveWorkerRejoinRequest request,
        CancellationToken ct)
    {
        var result = await Sender.Send(
            new ApproveWorkerRejoinRequestCommand(
                id,
                requestId,
                request.RequestRowVersion ?? string.Empty,
                request.TaskRowVersion ?? string.Empty,
                request.SelectedWorkerId),
            ct);
        return HandleResult(result);
    }

    [HttpPost("{id}/worker-rejoin-requests/{requestId}/deny", Name = "CareTasks_DenyWorkerRejoinRequest")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["requestRowVersion", "taskRowVersion"])]
    [ProducesResponseType(typeof(WorkerRejoinDecisionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> DenyWorkerRejoinRequestAsync(
        Guid id,
        Guid requestId,
        [FromBody] DenyWorkerRejoinRequest request,
        CancellationToken ct)
    {
        var result = await Sender.Send(
            new DenyWorkerRejoinRequestCommand(
                id,
                requestId,
                request.RequestRowVersion ?? string.Empty,
                request.TaskRowVersion ?? string.Empty),
            ct);
        return HandleResult(result);
    }

    [HttpPost("{id}/worker-rejoin-admission-reservations", Name = "CareTasks_ReserveWorkerRejoinAdmission")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["admissionReceiptId", "taskRowVersion"])]
    [ProducesResponseType(typeof(WorkerRejoinAdmissionReservationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ReserveWorkerRejoinAdmissionAsync(
        Guid id,
        [FromBody] ReserveWorkerRejoinAdmissionRequest request,
        CancellationToken ct)
    {
        var result = await Sender.Send(
            new ReserveWorkerRejoinAdmissionCommand(
                id,
                request.AdmissionReceiptId ?? string.Empty,
                request.TaskRowVersion ?? string.Empty),
            ct);
        return HandleResult(result);
    }
}
