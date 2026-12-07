using HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;
using HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;
using HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantPosition;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;
using HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/zones/{zoneId:guid}/rows/{rowId:guid}/positions")]
public sealed class PlantPositionsController : ApiControllerBase
{
    [HttpPost("preview", Name = "PlantPositions_PreviewPositions")]
    [ProducesResponseType(typeof(PlantPositionPreviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PreviewPositionsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromBody] PreviewPlantPositionsRequest request,
        CancellationToken ct)
    {
        var query = new PreviewPlantPositionsQuery(orchardId, zoneId, rowId, request.Mode, request.Count);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpPost(Name = "PlantPositions_ConfigurePositions")]
    [ProducesResponseType(typeof(ConfigurePlantPositionsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ConfigurePlantPositionsResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfigurePositionsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromBody] ConfigurePlantPositionsRequest request,
        CancellationToken ct)
    {
        var command = new ConfigurePlantPositionsCommand(
            orchardId,
            zoneId,
            rowId,
            request.Mode,
            request.Count,
            request.LayoutSnapshotToken);

        var result = await Sender.Send(command, ct);

        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        var hasMutations = result.Value.Positions.Any(p => p.ActionTaken == "Created" || p.ActionTaken == "Updated");
        if (hasMutations)
        {
            var location = $"/api/orchards/{orchardId}/zones/{zoneId}/rows/{rowId}/positions";
            return HandleCreatedResult(result, location);
        }

        return HandleResult(result);
    }

    [HttpPatch("{positionId:guid}", Name = "PlantPositions_CorrectPositionCoordinates")]
    [ProducesResponseType(typeof(PlantPositionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectPositionCoordinatesAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromRoute] Guid positionId,
        [FromBody] CorrectPlantPositionCoordinatesRequest request,
        CancellationToken ct)
    {
        var command = new CorrectPlantPositionCoordinatesCommand(
            orchardId,
            zoneId,
            rowId,
            positionId,
            request.Coordinates,
            request.RowVersion);

        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpGet(Name = "PlantPositions_GetPositions")]
    [ProducesResponseType(typeof(PlantPositionListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetPositionsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        CancellationToken ct)
    {
        var query = new GetPlantPositionsQuery(orchardId, zoneId, rowId);
        var result = await Sender.Send(query, ct);
        return HandleResult(result);
    }

    [HttpDelete("{positionId:guid}", Name = "PlantPositions_DeletePosition")]
    [ProducesResponseType(typeof(DeletePlantPositionResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeletePositionAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromRoute] Guid positionId,
        [FromQuery] string rowVersion,
        CancellationToken ct)
    {
        var command = new DeletePlantPositionCommand(orchardId, zoneId, rowId, positionId, rowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }

    [HttpDelete(Name = "PlantPositions_ClearRowPositions")]
    [ProducesResponseType(typeof(ClearRowPositionsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ClearRowPositionsAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid zoneId,
        [FromRoute] Guid rowId,
        [FromQuery] string rowVersion,
        CancellationToken ct)
    {
        var command = new ClearRowPlantPositionsCommand(orchardId, zoneId, rowId, rowVersion);
        var result = await Sender.Send(command, ct);
        return HandleResult(result);
    }
}
