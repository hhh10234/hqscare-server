using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCompletionHistory;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletion;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerCurrentCompletionTextChunks;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionPhotos;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerHistoryCompletionTextChunks;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

public sealed partial class WorkerPortalController
{
    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpGet("tasks/{id}/completion-history", Name = "WorkerPortal_GetCompletionHistory")]
    [StrictWorkerPortalJson(AllowBody = false, AllowedQueryParams = ["pageNumber", "pageSize", "historyRowVersion"])]
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerCurrentCompletionResponse), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>), StatusCodes.Status200OK)]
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
}
