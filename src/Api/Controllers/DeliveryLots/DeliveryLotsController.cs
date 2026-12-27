using HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;
using HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.CorrectReceipt;
using HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Commands.RespondToReceipt;
using HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Contracts;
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
    [ProducesResponseType<CreatedDeliveryLotResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(Guid orchardId, CreateDeliveryLotRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new CreateDeliveryLotCommand(orchardId, body.LotCode, body.SupplyRequestItemId,
            body.CropSeasonId, body.ZoneId, body.HarvestRecordId, body.SupplementaryRequestId, body.DeliveryDate,
            body.DeliveredQuantity, body.DeliveryInformation, body.DeliveryTripReference, body.ConfirmAboveAllocation), ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/delivery-lots/{result.Value.Id}" : null);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPut("/api/delivery-lots/{id:guid}")]
    [ProducesResponseType<DeliveryLotMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateDeliveryLotRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateDeliveryLotCommand(id, body.RowVersion, body.Reason, body.DeliveryDate,
            body.DeliveredQuantity, body.DeliveryInformation, body.DeliveryTripReference, body.ConfirmAboveAllocation), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/delivery-lots/{id:guid}/cancel")]
    [ProducesResponseType<DeliveryLotMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid id, CancelDeliveryLotRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CancelDeliveryLotCommand(id, body.RowVersion, body.Reason), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/inspect")]
    [ProducesResponseType<InspectedDeliveryLotResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> InspectAsync(Guid id, InspectDeliveryLotRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new InspectDeliveryLotCommand(id, body.RowVersion, body.AcceptedQuantity,
            body.RejectedQuantity, body.QualityResult, body.Grade, body.RejectionReason, body.DowngradedQuantity, body.ReturnedQuantity,
            body.DestroyedQuantity, body.DestructionReason), ct));

    // UC-091 (AMENDMENT-v0.7 §A2): record the weighed quantity of a lot awaiting receipt.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt")]
    [ProducesResponseType<DeliveryLotMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReceiveAsync(Guid id, ReceiveDeliveryLotRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReceiveDeliveryLotCommand(id, body.RowVersion, body.ReceivedQuantity, body.WeighingNote), ct));

    // GBR-136: correct the weighing before inspection.
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt-corrections")]
    [ProducesResponseType<DeliveryLotMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectReceiptAsync(Guid id, CorrectReceiptRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CorrectReceiptCommand(id, body.RowVersion, body.Reason, body.ReceivedQuantity, body.WeighingNote), ct));

    // UC-091 Step 5.1: the owner acknowledges or disputes the weighing of their own lot.
    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/delivery-lots/{id:guid}/receipt-response")]
    [ProducesResponseType<DeliveryLotMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RespondToReceiptAsync(Guid id, RespondToReceiptRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RespondToReceiptCommand(id, body.RowVersion, body.Action, body.Reason), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/delivery-lots/{id:guid}/inspection-corrections")]
    [ProducesResponseType<InspectedDeliveryLotResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CorrectInspectionAsync(Guid id, CorrectInspectionRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CorrectInspectionCommand(id, body.RowVersion, body.Reason, body.AcceptedQuantity,
            body.RejectedQuantity, body.QualityResult, body.Grade, body.RejectionReason, body.DowngradedQuantity, body.ReturnedQuantity,
            body.DestroyedQuantity, body.DestructionReason), ct));

    [HttpGet("/api/delivery-lots")]
    [ProducesResponseType<PaginatedList<DeliveryLotDetailResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetPagedAsync([FromQuery] DeliveryLotStatus? status, [FromQuery] Guid? itemId,
        [FromQuery] Guid? orchardId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetDeliveryLotsQuery(status, itemId, orchardId, pageNumber, pageSize), ct));

    [HttpGet("/api/delivery-lots/{id:guid}")]
    [ProducesResponseType<DeliveryLotDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetDeliveryLotQuery(id), ct));
}
