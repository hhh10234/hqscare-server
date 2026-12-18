using HQSCare.Application.Features.Plants.Commands.ChangePlantStatus;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.Commands.ReplacePlant;
using HQSCare.Application.Features.Plants.Commands.UpdatePlantInformation;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Application.Features.Plants.Queries.GetPlantDetail;
using HQSCare.Application.Features.Plants.Queries.GetPlantPositionHistory;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class PlantsController : ApiControllerBase
{
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(PlantDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPlantDetailQuery(id), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("positions/{positionId:guid}/history")]
    [ProducesResponseType(typeof(PlantPositionHistoryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPositionHistoryAsync(
        [FromRoute] Guid positionId,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetPlantPositionHistoryQuery(positionId), cancellationToken);
        return HandleResult(result);
    }

    [HttpPut("{id:guid}", Name = "Plants_UpdateInformation")]
    [ActionName("UpdateInformation")]
    [ProducesResponseType(typeof(PlantInformationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateInformationAsync(
        [FromRoute] Guid id,
        [FromBody] UpdatePlantInformationRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdatePlantInformationCommand(
            id,
            request.VarietyId,
            request.PlantingDate,
            request.Notes,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("/api/orchards/{orchardId:guid}/plants/registrations", Name = "Plants_RegisterPlants")]
    [ActionName("RegisterPlants")]
    [ProducesResponseType(typeof(RegisterPlantsResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RegisterPlantsAsync(
        [FromRoute] Guid orchardId,
        [FromBody] RegisterPlantsRequest request,
        CancellationToken cancellationToken)
    {
        var command = new RegisterPlantsCommand(
            orchardId,
            request.Mode,
            request.PositionIds,
            request.ZoneId,
            request.RowId,
            request.VarietyId,
            request.PlantingDate,
            request.InitialStatus,
            request.StatusEffectiveDate,
            request.StatusReason,
            request.Notes,
            request.ConfirmRemaining,
            request.ConfirmationSnapshotToken);

        var result = await Sender.Send(command, cancellationToken);
        return HandleCreatedResult(result);
    }

    [HttpPost("{id:guid}/status-changes")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ChangeStatusAsync(
        [FromRoute] Guid id,
        [FromBody] ChangePlantStatusRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ChangePlantStatusCommand(
            id,
            request.NewStatus,
            request.EffectiveDate,
            request.Reason,
            request.ConfirmedOpenTasksVersion,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [HttpPost("positions/{positionId:guid}/replacements")]
    [ProducesResponseType(typeof(ReplacePlantResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceAsync(
        [FromRoute] Guid positionId,
        [FromBody] ReplacePlantRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReplacePlantCommand(
            positionId,
            request.CurrentPlantId,
            request.VarietyId,
            request.PlantingDate,
            request.Reason,
            request.ConfirmedOpenTasksVersion,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        var location = result.IsSuccess ? $"/api/plants/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }
}
