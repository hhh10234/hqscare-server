using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRowNameOptions;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/zones/{zoneId:guid}/rows")]
public sealed class PlantingRowsController : ApiControllerBase
{
    [HttpGet(Name = "PlantingRows_GetRows")]
    [ProducesResponseType(typeof(PaginatedList<PlantingRowDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRowsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var query = new GetPlantingRowsQuery(orchardId, zoneId, pageNumber, pageSize);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpGet("{rowId:guid}", Name = "PlantingRows_GetRow")]
    [ProducesResponseType(typeof(PlantingRowDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRowAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        CancellationToken ct)
    {
        var query = new GetPlantingRowByIdQuery(orchardId, zoneId, rowId);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPost(Name = "PlantingRows_CreateRow")]
    [ProducesResponseType(typeof(PlantingRowDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRowAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromBody] CreatePlantingRowRequest request,
        CancellationToken ct)
    {
        var command = new CreatePlantingRowCommand(orchardId, zoneId, request.RowCode, request.RowName, request.RowLineGeometry);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpGet("name-options", Name = "PlantingRows_GetNameOptions")]
    [ProducesResponseType(typeof(PaginatedList<PlantingRowNameOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNameOptionsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromQuery] string? searchTerm = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await Sender.Send(new GetPlantingRowNameOptionsQuery(orchardId, zoneId, searchTerm, pageNumber, pageSize), ct);
        return HandleResult(result);
    }

    [HttpPost("by-name", Name = "PlantingRows_CreateByName")]
    [ProducesResponseType(typeof(PlantingRowNameOptionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateByNameAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromBody] CreatePlantingRowByNameRequest request,
        CancellationToken ct)
    {
        var command = new CreatePlantingRowByNameCommand(orchardId, zoneId, request.RowName, request.RowLineGeometry);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [HttpPut("{rowId:guid}", Name = "PlantingRows_UpdateRow")]
    [ProducesResponseType(typeof(UpdatePlantingRowResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> UpdateRowAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromBody] UpdatePlantingRowRequest request,
        CancellationToken ct)
    {
        var command = new UpdatePlantingRowCommand(orchardId, zoneId, rowId, request.RowName, request.RowLineGeometry, request.RowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpDelete("{rowId:guid}", Name = "PlantingRows_DeleteRow")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteRowAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromQuery] string rowVersion,
        CancellationToken ct)
    {
        var command = new DeletePlantingRowCommand(orchardId, zoneId, rowId, rowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }
}
