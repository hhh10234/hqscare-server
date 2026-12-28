using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Settlements.Commands.CancelStatement;
using HQSCare.Application.Features.Settlements.Commands.IssueStatements;
using HQSCare.Application.Features.Settlements.Commands.PrepareStatements;
using HQSCare.Application.Features.Settlements.Commands.RecordSettlementPayment;
using HQSCare.Application.Features.Settlements.Commands.RespondToStatement;
using HQSCare.Application.Features.Settlements.Commands.UpdateStatementDeductions;
using HQSCare.Application.Features.Settlements.Contracts;
using HQSCare.Application.Features.Settlements.Queries.GetContractStatements;
using HQSCare.Application.Features.Settlements.Queries.GetOrchardStatements;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// AMENDMENT-v0.9 §5 (UC-097 to UC-099): member settlement statements of an ended contract.
[Authorize]
public sealed class SettlementStatementsController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/output-contracts/{id:guid}/settlement-statements")]
    [ProducesResponseType<IReadOnlyList<SettlementStatementResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetContractStatementsQuery(id), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/settlement-statements/prepare")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PrepareAsync(Guid id, CancellationToken ct)
    {
        var result = await Sender.Send(new PrepareStatementsCommand(id), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPut("/api/output-contracts/{id:guid}/settlement-statements/{statementId:guid}")]
    [ProducesResponseType<SettlementMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateDeductionsAsync(Guid id, Guid statementId, UpdateStatementDeductionsRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new UpdateStatementDeductionsCommand(id, statementId, body.RowVersion, body.ExcludedInputHandoverLineIds,
            body.OtherDeductions), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/settlement-statements/issue")]
    [ProducesResponseType<IReadOnlyList<SettlementMutationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> IssueAsync(Guid id, IssueStatementsRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new IssueStatementsCommand(id, body.Statements), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/settlement-statements/{statementId:guid}/cancel")]
    [ProducesResponseType<SettlementMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(Guid id, Guid statementId, CancelStatementRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CancelStatementCommand(id, statementId, body.RowVersion, body.Reason), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/output-contracts/{id:guid}/settlement-statements/{statementId:guid}/payment")]
    [ProducesResponseType<SettlementMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RecordPaymentAsync(Guid id, Guid statementId, RecordSettlementPaymentRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RecordSettlementPaymentCommand(id, statementId, body.RowVersion, body.PaymentDate, body.Method, body.Reference,
            body.ReceiptUploadId, body.ReceiptUploadRowVersion), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("/api/orchards/{orchardId:guid}/settlement-statements")]
    [ProducesResponseType<PaginatedList<OrchardSettlementStatementResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardListAsync(Guid orchardId, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetOrchardStatementsQuery(orchardId, pageNumber, pageSize), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/orchards/{orchardId:guid}/settlement-statements/{id:guid}/response")]
    [ProducesResponseType<SettlementMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RespondAsync(Guid orchardId, Guid id, RespondToStatementRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RespondToStatementCommand(orchardId, id, body.RowVersion, body.Action, body.Reason), ct));
}
