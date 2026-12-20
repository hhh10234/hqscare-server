using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerProgressUpdates;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerResources;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTargetPlants;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerTaskDetail;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

public sealed partial class WorkerPortalController
{
    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}", Name = "WorkerPortal_GetTaskDetail")]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerTaskDetailResponse), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(PaginatedList<WorkerProgressUpdateItemResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerProgressUpdateResponse), StatusCodes.Status201Created)]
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
        [FromBody] CreateWorkerProgressUpdateRequest request,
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
    [ProducesResponseType(typeof(PaginatedList<WorkerResourceItemResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(PaginatedList<WorkerTargetPlantItemResponse>), StatusCodes.Status200OK)]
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
}
