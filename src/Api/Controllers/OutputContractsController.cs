using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.Commands.CompleteOutputContract;
using HQSCare.Application.Features.OutputContracts.Commands.CreateOutputContract;
using HQSCare.Application.Features.OutputContracts.DTOs;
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
