using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CloseShortOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.UpdateOutputContract;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachmentContent;
using HQSCare.Application.Features.OutputContracts.Queries.GetOutputContractAttachments;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class OutputContractsController : ApiControllerBase
{
    [HttpPost("/api/output-contracts")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(CreateOutputContractCommand command, CancellationToken ct)
    {
        var result = await Sender.Send(command, ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/output-contracts/{result.Value.Id}" : null);
    }

    [HttpGet("/api/output-contracts/{id:guid}")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetOutputContractQuery(id), ct));

    [HttpPost("/api/output-contracts/{id:guid}/complete")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CompleteAsync(Guid id, CompleteOutputContractBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CompleteOutputContractCommand(id, body.RowVersion, body.HandoverDate, body.BuyerDeliveries,
            body.FinalUploadIds, body.PrimaryFinalUploadId, body.UploadRowVersions), ct));

    // UC-031 Alt 1.1 (AMENDMENT-v0.5 §1): ends a contract that cannot be fully fulfilled.
    [HttpPost("/api/output-contracts/{id:guid}/close-short")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseShortAsync(Guid id, CloseShortOutputContractBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CloseShortOutputContractCommand(id, body.RowVersion, body.Reason, body.HandoverDate,
            body.BuyerDeliveries, body.FinalUploadIds, body.PrimaryFinalUploadId, body.UploadRowVersions), ct));

    // UC-031 Alt 1.2 (AMENDMENT-v0.5 §1): cancels a contract that has no delivery lot.
    [HttpPost("/api/output-contracts/{id:guid}/cancel")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid id, CancelOutputContractBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CancelOutputContractCommand(id, body.RowVersion, body.Reason), ct));

    // UC-088 (AMENDMENT-v0.5 §6): amends an open contract with a reason and an optional appendix.
    [HttpPut("/api/output-contracts/{id:guid}")]
    [ProducesResponseType<OutputContractDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(Guid id, UpdateOutputContractBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateOutputContractCommand
        {
            Id = id, RowVersion = body.RowVersion, Reason = body.Reason, BuyerName = body.BuyerName, SigningDate = body.SigningDate,
            ExpiryDate = body.ExpiryDate, Notes = body.Notes, Items = body.Items, RemovedItemIds = body.RemovedItemIds,
            AppendixUploadId = body.AppendixUploadId, UploadRowVersions = body.UploadRowVersions
        }, ct));

    [HttpGet("/api/output-contracts/{id:guid}/amendments")]
    [ProducesResponseType<PaginatedList<ContractAmendmentDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAmendmentsAsync(Guid id, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetContractAmendmentsQuery(id, pageNumber, pageSize), ct));

    [HttpGet("/api/output-contracts/{id:guid}/attachments")]
    [ProducesResponseType<PaginatedList<AttachmentMetadataDto>>(StatusCodes.Status200OK)]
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
}

public sealed record CompleteOutputContractBody(byte[] RowVersion, DateOnly? HandoverDate, IReadOnlyList<BuyerDeliveryInput> BuyerDeliveries,
    IReadOnlyList<Guid> FinalUploadIds, Guid? PrimaryFinalUploadId, IReadOnlyDictionary<string, string> UploadRowVersions);

public sealed record CloseShortOutputContractBody(byte[] RowVersion, string? Reason, DateOnly? HandoverDate,
    IReadOnlyList<BuyerDeliveryInput> BuyerDeliveries, IReadOnlyList<Guid> FinalUploadIds, Guid? PrimaryFinalUploadId,
    IReadOnlyDictionary<string, string> UploadRowVersions);

public sealed record CancelOutputContractBody(byte[] RowVersion, string? Reason);

public sealed record UpdateOutputContractBody(byte[] RowVersion, string? Reason, string BuyerName, DateOnly? SigningDate, DateOnly? ExpiryDate,
    string? Notes, IReadOnlyList<UpdateOutputContractItem> Items, IReadOnlyList<Guid> RemovedItemIds, Guid? AppendixUploadId,
    IReadOnlyDictionary<string, string> UploadRowVersions);
