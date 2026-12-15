using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;
using HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;
using HQSCare.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

public sealed partial class WorkerPortalController
{
    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpPost("tasks/{id}/photos", Name = "WorkerPortal_UploadPhoto")]
    [DisableFormValueModelBinding]
    [StrictWorkerPortalJson(AllowBody = false)]
    [ProducesResponseType(typeof(WorkerAttachmentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(WorkerAttachmentResponse), StatusCodes.Status200OK)]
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
            return CreatePayloadTooLargeProblem();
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
            return CreatePayloadTooLargeProblem();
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
        return await InlinePhotoResult.CreateAsync(Response, dto.ContentStream, dto.ContentType, dto.FileName,
            "no-store");
    }

    [Authorize(AuthenticationSchemes = AllWorkerSchemes, Policy = WorkerPortalSchemes.PolicyRequireWorkerTask)]
    [HttpPost("tasks/{id}/complete", Name = "WorkerPortal_CompleteTask")]
    [StrictWorkerPortalJson(AllowedBodyFields = ["photoAttachmentIds", "completionNotes", "rowVersion"])]
    [ProducesResponseType(typeof(WorkerCompleteTaskResponse), StatusCodes.Status200OK)]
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
        [FromBody] CompleteWorkerTaskRequest request,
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
}
