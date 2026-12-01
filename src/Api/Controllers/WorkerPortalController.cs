using HQSCare.Api.Errors;
using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Commands.BootstrapWorker;
using HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateRejoinRequest;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;
using HQSCare.Application.Features.WorkerPortal.Commands.JoinWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.RedeemWorkerRecovery;
using HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionTextChunks;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;
using HQSCare.Application.Features.WorkerPortal.Queries.PollWorkerRecovery;
using HQSCare.Domain.Common;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Controllers;

/// <summary>
/// Anonymous-capable Worker Portal endpoints (W1-W19) protected by dedicated Worker JWT schemes,
/// strict 16 KiB JSON guards, C2 distributed rate limits, and SQL security authority checks.
/// </summary>
[Route("api/worker-portal")]
[Authorize(AuthenticationSchemes = AllWorkerSchemes)]
public sealed class WorkerPortalController(
    IWorkerPortalRateLimiter rateLimiter,
    ICurrentUser currentUser) : ApiControllerBase
{
    private const string AllWorkerSchemes =
        $"{WorkerPortalSchemes.WorkerJoin},{WorkerPortalSchemes.WorkerRecovery},{WorkerPortalSchemes.WorkerTask}";

    [AllowAnonymous] // PUBLIC ENDPOINT
    [HttpPost("bootstrap", Name = "WorkerPortal_Bootstrap")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["invitationToken"])]
    [ProducesResponseType(typeof(WorkerBootstrapResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> BootstrapAsync(
        [FromBody] BootstrapWorkerPortalRequestDto request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new BootstrapWorkerCommand(request.InvitationToken ?? string.Empty), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerJoin)]
    [HttpPost("tasks/{id}/join", Name = "WorkerPortal_JoinTask")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["name", "phoneNumber"])]
    [ProducesResponseType(typeof(WorkerJoinSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(WorkerJoinSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(WorkerRecoveryReceiptDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> JoinTaskAsync(
        Guid id,
        [FromBody] JoinWorkerTaskRequestDto request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(
            new JoinWorkerTaskCommand(id, request.Name ?? string.Empty, request.PhoneNumber ?? string.Empty),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        return result.Value.Kind switch
        {
            WorkerJoinOutcomeKind.Created => Created($"/api/worker-portal/tasks/{id}", result.Value.Session),
            WorkerJoinOutcomeKind.ReplayedSession => Ok(result.Value.Session),
            WorkerJoinOutcomeKind.RecoveryPending => Accepted(result.Value.RecoveryReceipt),
            _ => Ok(result.Value.Session),
        };
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerJoin)]
    [HttpPost("tasks/{id}/rejoin-requests", Name = "WorkerPortal_CreateRejoinRequest")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["name", "phoneNumber"])]
    [ProducesResponseType(typeof(WorkerRecoveryReceiptDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateRejoinRequestAsync(
        Guid id,
        [FromBody] JoinWorkerTaskRequestDto request,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(
            new CreateRejoinRequestCommand(id, request.Name ?? string.Empty, request.PhoneNumber ?? string.Empty),
            ct);
        return result.IsSuccess
            ? Accepted(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerRecovery)]
    [HttpGet("tasks/{id}/rejoin-requests/{requestId}", Name = "WorkerPortal_GetRejoinRequestStatus")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerRejoinStatusResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetRejoinRequestStatusAsync(
        Guid id,
        Guid requestId,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new PollWorkerRecoveryQuery(id, requestId), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerRecovery)]
    [HttpPost("tasks/{id}/rejoin-requests/{requestId}/redeem", Name = "WorkerPortal_RedeemRejoinRequest")]
    [StrictWorkerPortalJson(AllowBody = false, DisallowNonEmptyBody = true)]
    [ProducesResponseType(typeof(WorkerJoinSessionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(WorkerJoinSessionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> RedeemRejoinRequestAsync(
        Guid id,
        Guid requestId,
        CancellationToken ct)
    {
        ApplySecurityHeaders();
        var result = await Sender.Send(new RedeemWorkerRecoveryCommand(id, requestId, HasNonEmptyBody: false), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        return result.Value.IsReplay
            ? Ok(result.Value.Session)
            : Created($"/api/worker-portal/tasks/{id}", result.Value.Session);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}", Name = "WorkerPortal_GetTaskDetail")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerTaskDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetTaskDetailAsync(
        Guid id,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerTaskDetailQuery(id), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-Task-RowVersion"] = result.Value.RowVersion;
        return Ok(result.Value);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/progress-updates", Name = "WorkerPortal_GetProgressUpdates")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(PaginatedList<WorkerProgressUpdateItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetProgressUpdatesAsync(
        Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerProgressUpdatesQuery(id, pageNumber, pageSize), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpPost("tasks/{id}/progress-updates", Name = "WorkerPortal_CreateProgressUpdate")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["note", "issueFlag", "rowVersion"])]
    [ProducesResponseType(typeof(WorkerProgressUpdateResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CreateProgressUpdateAsync(
        Guid id,
        [FromBody] CreateWorkerProgressUpdateRequestDto request,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: true, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(
            new CreateWorkerProgressUpdateCommand(id, request.Note, request.IssueFlag, request.RowVersion),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        var updatedRowVersion = result.Value.RowVersion;
        Response.Headers["X-Task-RowVersion"] = updatedRowVersion;
        return Created($"/api/worker-portal/tasks/{id}?progressId={result.Value.Id}", result.Value);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/resources", Name = "WorkerPortal_GetResources")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(PaginatedList<WorkerResourceItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetResourcesAsync(
        Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerResourcesQuery(id, pageNumber, pageSize), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/target-plants", Name = "WorkerPortal_GetTargetPlants")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(PaginatedList<WorkerTargetPlantItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetTargetPlantsAsync(
        Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerTargetPlantsQuery(id, pageNumber, pageSize), ct);
        return result.IsSuccess
            ? Ok(result.Value)
            : ResultExtensions.CreateProblemResult(result.Error, HttpContext);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/completion-history", Name = "WorkerPortal_GetCompletionHistory")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize", "historyRowVersion"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCompletionHistoryAsync(
        Guid id,
        [FromQuery] long pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? historyRowVersion = null,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerCompletionHistoryQuery(id, pageNumber, pageSize, historyRowVersion), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/current-completion", Name = "WorkerPortal_GetCurrentCompletion")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerCurrentCompletionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCurrentCompletionAsync(
        Guid id,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerCurrentCompletionQuery(id), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        if (result.Value.Payload is null)
        {
            return Content("null", "application/json");
        }

        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/current-completion/photos", Name = "WorkerPortal_GetCurrentCompletionPhotos")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["historyRowVersion", "pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCurrentCompletionPhotosAsync(
        Guid id,
        [FromQuery] string? historyRowVersion = null,
        [FromQuery] long pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerCurrentCompletionPhotosQuery(id, historyRowVersion, pageNumber, pageSize), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/current-completion/text-chunks", Name = "WorkerPortal_GetCurrentCompletionTextChunks")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["field", "historyRowVersion", "pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetCurrentCompletionTextChunksAsync(
        Guid id,
        [FromQuery] string? field = null,
        [FromQuery] string? historyRowVersion = null,
        [FromQuery] long pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(new GetWorkerCurrentCompletionTextChunksQuery(id, field, historyRowVersion, pageNumber, pageSize), ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/completion-history/{historyOrdinal}/photos", Name = "WorkerPortal_GetHistoryCompletionPhotos")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["historyRowVersion", "pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetHistoryCompletionPhotosAsync(
        Guid id,
        long historyOrdinal,
        [FromQuery] string? historyRowVersion = null,
        [FromQuery] long pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(
            new GetWorkerHistoryCompletionPhotosQuery(id, historyOrdinal, historyRowVersion, pageNumber, pageSize),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/completion-history/{historyOrdinal}/text-chunks", Name = "WorkerPortal_GetHistoryCompletionTextChunks")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["field", "historyRowVersion", "pageNumber", "pageSize"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetHistoryCompletionTextChunksAsync(
        Guid id,
        long historyOrdinal,
        [FromQuery] string? field = null,
        [FromQuery] string? historyRowVersion = null,
        [FromQuery] long pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, isMutation: false, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(
            new GetWorkerHistoryCompletionTextChunksQuery(id, historyOrdinal, field, historyRowVersion, pageNumber, pageSize),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-History-RowVersion"] = result.Value.HistoryRowVersion;
        return Ok(result.Value.Payload);
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpPost("tasks/{id}/photos", Name = "WorkerPortal_UploadPhoto")]
    [DisableFormValueModelBinding]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(WorkerAttachmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status507InsufficientStorage)]
    public async Task<IActionResult> UploadPhotoAsync(
        Guid id,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, WorkerRateLimitBucket.PhotoUploadStart, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        if (Request.ContentLength > MultipartRequestExtensions.MaxEnvelopeBytes)
        {
            return CreatePayloadTooLargeResult();
        }

        var streamSourceResult = Request.CreatePhotoMultipartStreamSource();
        if (streamSourceResult.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(streamSourceResult.Error, HttpContext);
        }

        var idempotencyKey = Request.Headers.TryGetValue("Idempotency-Key", out var idemValues)
            ? idemValues.FirstOrDefault()
            : null;

        try
        {
            var result = await Sender.Send(
                new UploadWorkerPhotoCommand(id, streamSourceResult.Value, idempotencyKey),
                ct);
            if (result.IsFailure)
            {
                return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
            }

            var uploadResult = result.Value;
            if (uploadResult.IsIdempotentReplay)
            {
                return Ok(uploadResult.Attachment);
            }

            var locationUri = $"/api/worker-portal/tasks/{id}/photos/{uploadResult.Attachment.Id}";
            return Created(locationUri, uploadResult.Attachment);
        }
        catch (MultipartEnvelopeTooLargeException)
        {
            return CreatePayloadTooLargeResult();
        }
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/photos/{photoId}", Name = "WorkerPortal_GetPhoto")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPhotoAsync(
        Guid id,
        Guid photoId,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, WorkerRateLimitBucket.PhotoDownloadStart, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        HttpContext.Response.RegisterForDispose(streamCts);
        streamCts.CancelAfter(TimeSpan.FromSeconds(90));

        var result = await Sender.Send(new GetWorkerPhotoQuery(id, photoId), streamCts.Token);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        var dto = result.Value;
        try
        {
            ApplySecurityHeaders();

            var contentDisposition = new ContentDispositionHeaderValue("inline");
            contentDisposition.SetHttpFileName(dto.FileName);
            if (string.IsNullOrEmpty(contentDisposition.FileNameStar.Value))
            {
                contentDisposition.FileNameStar = $"UTF-8''{Uri.EscapeDataString(dto.FileName)}";
            }

            Response.Headers.ContentDisposition = contentDisposition.ToString();

            return new FileStreamResult(dto.ContentStream, dto.ContentType)
            {
                EnableRangeProcessing = false
            };
        }
        catch
        {
            await dto.ContentStream.DisposeAsync();
            throw;
        }
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpPost("tasks/{id}/complete", Name = "WorkerPortal_CompleteTask")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["photoAttachmentIds", "completionNotes", "rowVersion"])]
    [ProducesResponseType(typeof(WorkerCompleteTaskResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> CompleteTaskAsync(
        Guid id,
        [FromBody] CompleteWorkerTaskRequestDto request,
        CancellationToken ct = default)
    {
        ApplySecurityHeaders();
        var rateLimited = await EnforceWorkerRateLimitAsync(id, WorkerRateLimitBucket.ProgressOrComplete, ct);
        if (rateLimited is not null)
        {
            return rateLimited;
        }

        var result = await Sender.Send(
            new CompleteWorkerTaskCommand(id, request.PhotoAttachmentIds, request.CompletionNotes, request.RowVersion),
            ct);
        if (result.IsFailure)
        {
            return ResultExtensions.CreateProblemResult(result.Error, HttpContext);
        }

        Response.Headers["X-Task-RowVersion"] = result.Value.RowVersion;
        return Ok(result.Value);
    }

    private void ApplySecurityHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
    }

    private ObjectResult CreatePayloadTooLargeResult()
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status413PayloadTooLarge,
            Title = "Request payload too large.",
            Detail = "The multipart upload request exceeds the 12 MiB maximum allowed size."
        };
        ProblemDetailsDefaults.Apply(problem, HttpContext, ApiErrorCodes.InvalidInput);
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status413PayloadTooLarge,
            ContentTypes = { ProblemDetailsDefaults.ProblemJsonMediaType }
        };
    }

    private Task<IActionResult?> EnforceWorkerRateLimitAsync(
        Guid routeTaskId,
        bool isMutation,
        CancellationToken ct)
        => EnforceWorkerRateLimitAsync(
            routeTaskId,
            isMutation ? WorkerRateLimitBucket.ProgressOrComplete : WorkerRateLimitBucket.Read,
            ct);

    private async Task<IActionResult?> EnforceWorkerRateLimitAsync(
        Guid routeTaskId,
        WorkerRateLimitBucket bucket,
        CancellationToken ct)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor
            || workerActor.TaskId != routeTaskId)
        {
            return null;
        }

        Result rateResult = bucket switch
        {
            WorkerRateLimitBucket.ProgressOrComplete => await rateLimiter.CheckAndConsumeWorkerProgressOrCompleteAsync(workerActor.SessionId, workerActor.TaskId, ct),
            WorkerRateLimitBucket.PhotoUploadStart => await rateLimiter.CheckAndConsumeWorkerPhotoUploadStartAsync(workerActor.SessionId, workerActor.TaskId, ct),
            WorkerRateLimitBucket.PhotoDownloadStart => await rateLimiter.CheckAndConsumeWorkerPhotoDownloadStartAsync(workerActor.SessionId, workerActor.TaskId, ct),
            _ => await rateLimiter.CheckAndConsumeWorkerReadAsync(workerActor.SessionId, workerActor.TaskId, ct),
        };

        return rateResult.IsFailure
            ? ResultExtensions.CreateProblemResult(rateResult.Error, HttpContext)
            : null;
    }

    private enum WorkerRateLimitBucket
    {
        Read = 0,
        ProgressOrComplete = 1,
        PhotoUploadStart = 2,
        PhotoDownloadStart = 3
    }
}
