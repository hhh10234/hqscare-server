using HQSCare.Api.Extensions;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Findings.Commands.AddFindingObservation;
using HQSCare.Application.Features.Findings.Commands.CreateCorrectiveCareTask;
using HQSCare.Application.Features.Findings.Commands.CreateFinding;
using HQSCare.Application.Features.Findings.Commands.ResolveFinding;
using HQSCare.Application.Features.Findings.Commands.UploadFindingPhoto;
using HQSCare.Application.Features.Findings.DTOs;
using HQSCare.Application.Features.Findings.Queries.GetFindingById;
using HQSCare.Application.Features.Findings.Queries.GetFindingPhoto;
using HQSCare.Application.Features.Findings.Queries.GetFindingsPaged;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId}/findings")]
public sealed class FindingsController : ApiControllerBase
{
    [HttpPost(Name = "Findings_Create")]
    [ActionName("Create")]
    [ProducesResponseType(typeof(FindingDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateFindingRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateFindingCommand(
            orchardId,
            request.RecordedDate,
            request.AffectedScope,
            request.AffectedZoneId,
            request.AffectedRowId,
            request.AffectedPlantId,
            request.InspectionResultId,
            request.Description,
            request.Notes);

        var result = await Sender.Send(command, cancellationToken);
        if (result.IsFailure &&
            InspectionsController.TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
        {
            return rootProblem;
        }

        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/findings/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet(Name = "Findings_GetPaged")]
    [ActionName("GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<FindingSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? status = null,
        [FromQuery] bool? isUnresolved = null,
        [FromQuery] string? affectedScope = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetFindingsPagedQuery(
            orchardId,
            pageNumber,
            pageSize,
            status,
            isUnresolved,
            affectedScope,
            fromDate,
            toDate);

        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("{findingId}", Name = "Findings_GetById")]
    [ActionName("GetById")]
    [ProducesResponseType(typeof(FindingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetFindingByIdQuery(orchardId, findingId);
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpPost("{findingId}/observations", Name = "Findings_AddObservation")]
    [ActionName("AddObservation")]
    [ProducesResponseType(typeof(FindingObservationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> AddObservationAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        [FromBody] AddFindingObservationRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new AddFindingObservationCommand(
            orchardId,
            findingId,
            request.ObservationDate,
            request.Observation,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        if (result.IsFailure &&
            InspectionsController.TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
        {
            return rootProblem;
        }

        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/findings/{findingId}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("{findingId}/resolve", Name = "Findings_Resolve")]
    [ActionName("Resolve")]
    [ProducesResponseType(typeof(FindingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ResolveAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        [FromBody] ResolveFindingRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new ResolveFindingCommand(
            orchardId,
            findingId,
            request.ResolvedDate,
            request.ConcludingObservation,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        if (result.IsFailure &&
            InspectionsController.TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
        {
            return rootProblem;
        }

        return HandleResult(result);
    }

    [HttpPost("{findingId}/corrective-tasks", Name = "Findings_CreateCorrectiveTask")]
    [ActionName("CreateCorrectiveTask")]
    [ProducesResponseType(typeof(CareTaskCreatedResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateCorrectiveTaskAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        [FromBody] CreateCorrectiveCareTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateCorrectiveCareTaskCommand(
            orchardId,
            findingId,
            request.ExecutionDate,
            request.ChosenTreatment,
            request.WorkInstructions,
            request.Notes,
            request.FindingRowVersion,
            request.PlannedResources);

        var result = await Sender.Send(command, cancellationToken);
        if (result.IsFailure &&
            InspectionsController.TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
        {
            return rootProblem;
        }

        var location = result.IsSuccess ? $"/api/care-tasks/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPost("{findingId}/photos", Name = "Findings_UploadPhoto")]
    [ActionName("UploadPhoto")]
    [DisableFormValueModelBinding]
    [ProducesResponseType(typeof(FindingPhotoAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(FindingPhotoAttachmentDto), StatusCodes.Status200OK)]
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
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        CancellationToken cancellationToken = default)
    {
        if (Request.ContentLength > MultipartRequestExtensions.MaxEnvelopeBytes)
        {
            return CreatePayloadTooLargeProblem();
        }

        var streamSourceResult = Request.CreatePhotoMultipartStreamSource();
        if (streamSourceResult.IsFailure)
        {
            if (InspectionsController.TryCreateBusinessRootValidationProblem(this, streamSourceResult.Error) is { } multipartRootProblem)
            {
                return multipartRootProblem;
            }

            return HandleResult(Result.Failure(streamSourceResult.Error));
        }

        var idempotencyKey = Request.Headers.TryGetValue("Idempotency-Key", out var idemValues)
            ? idemValues.FirstOrDefault()
            : null;

        try
        {
            var command = new UploadFindingPhotoCommand(orchardId, findingId, streamSourceResult.Value, idempotencyKey);
            var result = await Sender.Send(command, cancellationToken);
            if (result.IsFailure)
            {
                if (InspectionsController.TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
                {
                    return rootProblem;
                }

                return HandleResult(result);
            }

            var uploadResult = result.Value;
            if (uploadResult.IsIdempotentReplay)
            {
                return Ok(uploadResult.Attachment);
            }

            var locationUri = $"/api/orchards/{orchardId}/findings/{findingId}/photos/{uploadResult.Attachment.Id}";
            return Created(locationUri, uploadResult.Attachment);
        }
        catch (MultipartEnvelopeTooLargeException)
        {
            return CreatePayloadTooLargeProblem();
        }
    }

    [HttpGet("{findingId}/photos/{photoId}", Name = "Findings_GetPhoto")]
    [ActionName("GetPhoto")]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "image/jpeg", "image/png", "image/webp")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetPhotoAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid findingId,
        [FromRoute] Guid photoId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetFindingPhotoQuery(orchardId, findingId, photoId);
        var result = await Sender.Send(query, cancellationToken);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        var dto = result.Value;
        try
        {
            Response.Headers["Cache-Control"] = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";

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
}
