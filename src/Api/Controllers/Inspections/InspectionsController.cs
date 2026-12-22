using System.Diagnostics;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Inspections.Commands.CreateInspection;
using HQSCare.Application.Features.Inspections.Contracts;
using HQSCare.Application.Features.Inspections.Queries.GetInspectionById;
using HQSCare.Application.Features.Inspections.Queries.GetInspectionsPaged;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId}/inspections")]
public sealed class InspectionsController : ApiControllerBase
{
    [HttpPost(Name = "Inspections_Create")]
    [ActionName("Create")]
    [ProducesResponseType(typeof(InspectionDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateInspectionRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = new CreateInspectionCommand(
            orchardId,
            request.InspectionDate,
            request.Scope,
            request.TargetZoneId,
            request.TargetRowId,
            request.TargetPlantId,
            request.PlannedCareActionId,
            request.Result,
            request.Notes);

        var result = await Sender.Send(command, cancellationToken);
        if (result.IsFailure && TryCreateBusinessRootValidationProblem(this, result.Error) is { } rootProblem)
        {
            return rootProblem;
        }

        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/inspections/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{inspectionId:guid}", Name = "Inspections_Correct")]
    [ActionName("Correct")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CorrectAsync(Guid orchardId, Guid inspectionId,
        [FromBody] CorrectOrchardInspectionRequest request, CancellationToken ct)
    {
        var command = new CreateInspectionCommand(orchardId, request.InspectionDate, request.Scope,
            request.TargetZoneId, request.TargetRowId, request.TargetPlantId,
            request.PlannedCareActionId, request.Result, request.Notes)
        {
            ExistingInspectionId = inspectionId,
            Reason = request.Reason,
            RowVersion = request.RowVersion
        };
        var result = await Sender.Send(command, ct);
        return result.IsSuccess ? NoContent()
            : TryCreateBusinessRootValidationProblem(this, result.Error) ?? HandleResult(result);
    }

    [HttpGet(Name = "Inspections_GetPaged")]
    [ActionName("GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<InspectionSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? scope = null,
        [FromQuery] string? result = null,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetInspectionsPagedQuery(
            orchardId,
            pageNumber,
            pageSize,
            scope,
            result,
            fromDate,
            toDate);

        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    [HttpGet("{inspectionId}", Name = "Inspections_GetById")]
    [ActionName("GetById")]
    [ProducesResponseType(typeof(InspectionDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid inspectionId,
        CancellationToken cancellationToken = default)
    {
        var query = new GetInspectionByIdQuery(orchardId, inspectionId);
        return HandleResult(await Sender.Send(query, cancellationToken));
    }

    // SPEC §10.2: non-ValidationError domain/business Validation errors map directly to HTTP 400 root ProblemDetails
    // without a child validationErrors array (ResultExtensions is out of scope and injects validationErrors on all Validation errors).
    internal static IActionResult? TryCreateBusinessRootValidationProblem(ControllerBase controller, Error? error)
    {
        if (error is null || error.Type != ErrorType.Validation || error is ValidationError)
        {
            return null;
        }

        var problemDetails = controller.ProblemDetailsFactory is not null && controller.HttpContext is not null
            ? controller.ProblemDetailsFactory.CreateProblemDetails(
                controller.HttpContext,
                statusCode: StatusCodes.Status400BadRequest,
                detail: error.Description,
                instance: controller.HttpContext.Request.Path.Value)
            : new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Bad Request",
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                Detail = error.Description,
                Instance = controller.HttpContext?.Request.Path.Value
            };

        problemDetails.Status ??= StatusCodes.Status400BadRequest;
        problemDetails.Title ??= "Bad Request";
        problemDetails.Type ??= "https://tools.ietf.org/html/rfc9110#section-15.5.1";
        problemDetails.Extensions["errorCode"] = error.Code;
        problemDetails.Extensions.Remove("errors");
        problemDetails.Extensions.Remove("validationErrors");

        if (!problemDetails.Extensions.ContainsKey("traceId"))
        {
            problemDetails.Extensions["traceId"] = Activity.Current?.Id ?? controller.HttpContext?.TraceIdentifier;
        }

        var objectResult = new ObjectResult(problemDetails)
        {
            StatusCode = StatusCodes.Status400BadRequest
        };
        objectResult.ContentTypes.Add("application/problem+json");
        return objectResult;
    }
}
