using HQSCare.Application.Features.BuyerShipments.Commands.RecordBuyerReturn;
using HQSCare.Application.Features.BuyerShipments.Commands.RecordShipment;
using HQSCare.Application.Features.BuyerShipments.Contracts;
using HQSCare.Application.Features.BuyerShipments.Queries.GetBuyerShipments;
using HQSCare.Application.Features.BuyerShipments.Queries.GetShipmentProposal;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// AMENDMENT-v0.9 §2, §3 (UC-095, UC-096): shipments to the buyer and goods the buyer returned.
[Authorize]
public sealed class BuyerShipmentsController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/output-contracts/{id:guid}/shipment-proposal")]
    [ProducesResponseType<ShipmentProposalResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProposalAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetShipmentProposalQuery(id), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/output-contracts/{id:guid}/shipments")]
    [ProducesResponseType<IReadOnlyList<BuyerShipmentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetBuyerShipmentsQuery(id), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/shipments")]
    [ProducesResponseType<ShipmentMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordAsync(Guid id, RecordShipmentRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RecordShipmentCommand(id, body.ShipmentCode, body.ShipmentDate, body.Note, body.Lines,
            body.ConfirmAboveTolerance, body.UploadIds, body.UploadRowVersions), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/shipments/{shipmentId:guid}/returns")]
    [ProducesResponseType<ShipmentMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordReturnAsync(Guid id, Guid shipmentId, RecordBuyerReturnRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RecordBuyerReturnCommand(id, shipmentId, body.ReturnDate, body.ReasonGroup, body.Note, body.Lines), ct));
}
