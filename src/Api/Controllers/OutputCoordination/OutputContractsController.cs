using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.RemoveContractDocument;
using HQSCare.Application.Features.OutputContracts.Commands.SetDeliverySchedule;
using HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;
using HQSCare.Application.Features.OutputContracts.Contracts;
using HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class OutputContractsController : ApiControllerBase
{
    [HttpPost("/api/output-contracts")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(CreateOutputContractRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(
            new CreateOutputContractCommand
            {
                ContractCode = request.ContractCode,
                BuyerName = request.BuyerName,
                SigningDate = request.SigningDate,
                ExpiryDate = request.ExpiryDate,
                Notes = request.Notes,
                PenaltyTerms = request.PenaltyTerms,
                Items = request.Items,
                CommercialUploadIds = request.CommercialUploadIds,
                UploadRowVersions = request.UploadRowVersions
            },
            ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/output-contracts/{result.Value.Id}" : null);
    }

    [HttpGet("/api/output-contracts")]
    [ProducesResponseType<PaginatedList<OutputContractSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetListAsync([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, [FromQuery] string? searchTerm = null,
        [FromQuery] OutputContractStatus? status = null, [FromQuery] DateOnly? signedFrom = null, [FromQuery] DateOnly? signedTo = null,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetOutputContractsQuery(pageNumber, pageSize, searchTerm, status, signedFrom, signedTo), ct));

    [HttpGet("/api/output-contracts/{id:guid}")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetOutputContractQuery(id), ct));

    [HttpPost("/api/output-contracts/{id:guid}/complete")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CompleteAsync(Guid id, CompleteOutputContractRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CompleteOutputContractCommand(id, body.RowVersion, body.HandoverDate,
            body.FinalUploadIds, body.PrimaryFinalUploadId, body.UploadRowVersions), ct));

    // UC-031 Alt 1.1 (AMENDMENT-v0.5 §1): ends a contract that cannot be fully fulfilled.
    [HttpPost("/api/output-contracts/{id:guid}/close-short")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseShortAsync(Guid id, CloseShortOutputContractRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CloseShortOutputContractCommand(id, body.RowVersion, body.Reason, body.HandoverDate,
            body.FinalUploadIds, body.PrimaryFinalUploadId, body.UploadRowVersions), ct));

    // UC-031 Alt 1.2 (AMENDMENT-v0.5 §1): cancels a contract that has no delivery lot.
    [HttpPost("/api/output-contracts/{id:guid}/cancel")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid id, CancelOutputContractRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CancelOutputContractCommand(id, body.RowVersion, body.Reason), ct));

    // UC-088 (AMENDMENT-v0.5 §6): amends an open contract with a reason and an optional appendix.
    [HttpPut("/api/output-contracts/{id:guid}")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateOutputContractRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateOutputContractCommand
        {
            Id = id, RowVersion = body.RowVersion, Reason = body.Reason, BuyerName = body.BuyerName, SigningDate = body.SigningDate,
            ExpiryDate = body.ExpiryDate, Notes = body.Notes, PenaltyTerms = body.PenaltyTerms, Items = body.Items, RemovedItemIds = body.RemovedItemIds,
            AppendixUploadId = body.AppendixUploadId, UploadRowVersions = body.UploadRowVersions
        }, ct));

    // UC-101 (AMENDMENT-v0.9 §7): replaces the delivery tranches of one item; an empty list removes the schedule.
    [HttpPut("/api/output-contracts/{id:guid}/items/{itemId:guid}/delivery-schedule")]
    [ProducesResponseType<OutputContractDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SetDeliveryScheduleAsync(Guid id, Guid itemId, DeliveryScheduleRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new SetDeliveryScheduleCommand(id, itemId, body.RowVersion, body.Tranches), ct));

    [HttpGet("/api/output-contracts/{id:guid}/amendments")]
    [ProducesResponseType<PaginatedList<ContractAmendmentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAmendmentsAsync(Guid id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetContractAmendmentsQuery(id, pageNumber, pageSize), ct));

    [HttpGet("/api/output-contracts/{id:guid}/attachments")]
    [ProducesResponseType<PaginatedList<AttachmentMetadataResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAttachmentsAsync(Guid id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetOutputContractAttachmentsQuery(id, pageNumber, pageSize), ct));

    [HttpGet("/api/output-contracts/{id:guid}/attachments/{attachmentId:guid}/content")]
    [ProducesResponseType(typeof(Stream), StatusCodes.Status200OK, "application/octet-stream")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAttachmentContentAsync(Guid id, Guid attachmentId, CancellationToken ct)
    {
        var result = await Sender.Send(new GetOutputContractAttachmentContentQuery(id, attachmentId), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }

        var content = result.Value;
        Response.RegisterForDisposeAsync(content);
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = "no-store, private";
        Response.ContentLength = content.Length;
        return File(content.Content, "application/octet-stream", content.FileName);
    }

    // GBR-156: a wrongly uploaded document leaves the contract with a reason; the right file may take its place in the same request.
    [HttpPost("/api/output-contracts/{id:guid}/attachments/{attachmentId:guid}/removal")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveAttachmentAsync(Guid id, Guid attachmentId, RemoveContractDocumentRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new RemoveContractDocumentCommand(id, attachmentId, body.Reason, body.ReplacementUploadId,
            body.ReplacementUploadRowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }
}
