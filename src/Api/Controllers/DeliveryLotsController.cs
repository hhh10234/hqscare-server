using HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;
using HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.CorrectReceipt;
using HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.RespondToReceipt;
using HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Queries.GetDeliveryLots;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
public sealed class DeliveryLotsController : ApiControllerBase
{
    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/orchards/{orchardId:guid}/delivery-lots")]
    [ProducesResponseType<CreatedDeliveryLotDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(Guid orchardId, CreateDeliveryLotBody body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateDeliveryLotCommand(orchardId, body.LotCode, body.SupplyRequestItemId,
            body.CropSeasonId, body.ZoneId, body.HarvestRecordId, body.SupplementaryRequestId, body.DeliveryDate,
            body.DeliveredQuantity, body.DeliveryInformation, body.DeliveryTripReference, body.ConfirmAboveAllocation), ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/delivery-lots/{result.Value.Id}" : null);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPut("/api/delivery-lots/{id:guid}")]
    [ProducesResponseType<DeliveryLotMutationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateDeliveryLotBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateDeliveryLotCommand(id, body.RowVersion, body.Reason, body.DeliveryDate,
            body.DeliveredQuantity, body.DeliveryInformation, body.DeliveryTripReference, body.ConfirmAboveAllocation), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/delivery-lots/{id:guid}/cancel")]
    [ProducesResponseType<DeliveryLotMutationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid id, CancelDeliveryLotBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CancelDeliveryLotCommand(id, body.RowVersion, body.Reason), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/inspect")]
    [ProducesResponseType<InspectedDeliveryLotDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> InspectAsync(Guid id, InspectDeliveryLotBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new InspectDeliveryLotCommand(id, body.RowVersion, body.AcceptedQuantity,
            body.RejectedQuantity, body.QualityResult, body.Grade, body.RejectionReason, body.DowngradedQuantity, body.ReturnedQuantity,
            body.DestroyedQuantity, body.DestructionReason), ct));

    // UC-091 (AMENDMENT-v0.7 §A2): record the weighed quantity of a lot awaiting receipt.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt")]
    [ProducesResponseType<DeliveryLotMutationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReceiveAsync(Guid id, ReceiveDeliveryLotBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReceiveDeliveryLotCommand(id, body.RowVersion, body.ReceivedQuantity, body.WeighingNote), ct));

    // GBR-136: correct the weighing before inspection.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt-corrections")]
    [ProducesResponseType<DeliveryLotMutationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectReceiptAsync(Guid id, CorrectReceiptBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CorrectReceiptCommand(id, body.RowVersion, body.Reason, body.ReceivedQuantity, body.WeighingNote), ct));

    // UC-091 Step 5.1: the owner acknowledges or disputes the weighing of their own lot.
    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt-response")]
    [ProducesResponseType<DeliveryLotMutationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RespondToReceiptAsync(Guid id, RespondToReceiptBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RespondToReceiptCommand(id, body.RowVersion, body.Action, body.Reason), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/inspection-corrections")]
    [ProducesResponseType<InspectedDeliveryLotDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectInspectionAsync(Guid id, CorrectInspectionBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CorrectInspectionCommand(id, body.RowVersion, body.Reason, body.AcceptedQuantity,
            body.RejectedQuantity, body.QualityResult, body.Grade, body.RejectionReason, body.DowngradedQuantity, body.ReturnedQuantity,
            body.DestroyedQuantity, body.DestructionReason), ct));

    [HttpGet("/api/delivery-lots")]
    [ProducesResponseType<PaginatedList<DeliveryLotDetailDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync([FromQuery] DeliveryLotStatus? status, [FromQuery] Guid? itemId,
        [FromQuery] Guid? orchardId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetDeliveryLotsQuery(status, itemId, orchardId, pageNumber, pageSize), ct));

    [HttpGet("/api/delivery-lots/{id:guid}")]
    [ProducesResponseType<DeliveryLotDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetDeliveryLotQuery(id), ct));
}

public sealed record InspectDeliveryLotBody(byte[] RowVersion, decimal? AcceptedQuantity, decimal? RejectedQuantity,
    string QualityResult, string? Grade, string? RejectionReason, decimal? DowngradedQuantity = null, decimal? ReturnedQuantity = null,
    decimal? DestroyedQuantity = null, string? DestructionReason = null);

public sealed record ReceiveDeliveryLotBody(byte[] RowVersion, decimal? ReceivedQuantity, string? WeighingNote = null);

public sealed record CorrectReceiptBody(byte[] RowVersion, string? Reason, decimal? ReceivedQuantity, string? WeighingNote = null);

public sealed record RespondToReceiptBody(byte[] RowVersion, string? Action, string? Reason = null);

public sealed record CreateDeliveryLotBody(string LotCode, Guid SupplyRequestItemId, Guid CropSeasonId, Guid ZoneId,
    Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly? DeliveryDate, decimal? DeliveredQuantity, string DeliveryInformation,
    string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false);

public sealed record UpdateDeliveryLotBody(byte[] RowVersion, string? Reason, DateOnly? DeliveryDate, decimal? DeliveredQuantity,
    string DeliveryInformation, string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false);

public sealed record CancelDeliveryLotBody(byte[] RowVersion, string? Reason);

public sealed record CorrectInspectionBody(byte[] RowVersion, string? Reason, decimal? AcceptedQuantity, decimal? RejectedQuantity,
    string QualityResult, string? Grade, string? RejectionReason, decimal? DowngradedQuantity = null, decimal? ReturnedQuantity = null,
    decimal? DestroyedQuantity = null, string? DestructionReason = null);
