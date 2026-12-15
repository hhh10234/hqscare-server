using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;
using HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecord;
using HQSCare.Application.Features.HarvestRecords.Queries.GetHarvestRecords;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Harvest records are private to the orchard owner (UC-079, GBR-04): the role gate admits only Orchard Owners, and every
// handler also checks that the crop season belongs to the caller, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/crop-seasons/{cropSeasonId:guid}/harvests")]
public sealed class HarvestRecordsController : ApiControllerBase
{
    [HttpGet(Name = "HarvestRecords_GetList")]
    [ProducesResponseType(typeof(PaginatedList<HarvestRecordResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(
        [FromRoute] Guid cropSeasonId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        return HandleResult(await Sender.Send(new GetHarvestRecordsQuery(cropSeasonId, pageNumber, pageSize), ct));
    }

    [HttpGet("{harvestRecordId:guid}", Name = "HarvestRecords_GetById")]
    [ProducesResponseType(typeof(HarvestRecordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid cropSeasonId,
        [FromRoute] Guid harvestRecordId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetHarvestRecordQuery(cropSeasonId, harvestRecordId), ct));
    }

    [HttpPost(Name = "HarvestRecords_Create")]
    [ProducesResponseType(typeof(RecordHarvestResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromRoute] Guid cropSeasonId,
        [FromBody] RecordHarvestRequest request,
        CancellationToken ct)
    {
        var command = new RecordHarvestCommand(
            cropSeasonId,
            request.HarvestDate,
            request.MeasurementUnitId,
            request.EnteredQuantity,
            request.EstimatedDiscardedQuantityKg,
            ToInputs(request.GradeQuantities));
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/crop-seasons/{cropSeasonId}/harvests/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{harvestRecordId:guid}", Name = "HarvestRecords_Correct")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CorrectAsync(
        [FromRoute] Guid cropSeasonId,
        [FromRoute] Guid harvestRecordId,
        [FromBody] CorrectHarvestRecordRequest request,
        CancellationToken ct)
    {
        var command = new CorrectHarvestRecordCommand(
            cropSeasonId,
            harvestRecordId,
            request.MeasurementUnitId,
            request.EnteredQuantity,
            request.EstimatedDiscardedQuantityKg,
            ToInputs(request.GradeQuantities),
            request.CorrectionReason,
            request.RowVersion);
        return HandleResult(await Sender.Send(command, ct));
    }

    private static List<HarvestGradeQuantityInput?>? ToInputs(IReadOnlyList<HarvestGradeQuantityRequest?>? lines) =>
        lines?.Select(line => line is null ? null : new HarvestGradeQuantityInput(line.HarvestGradeId, line.QuantityKg)).ToList();
}
