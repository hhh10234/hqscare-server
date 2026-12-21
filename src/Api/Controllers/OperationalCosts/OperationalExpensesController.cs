using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses.Commands.ChangeOperationalExpense;
using HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpense;
using HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpenses;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// Operational expenses are private to the orchard owner (UC-075, GBR-102): the role gate admits only Orchard Owners, and every
// handler also checks that the orchard belongs to the caller, answering 404 otherwise.
[Authorize(Roles = Roles.OrchardOwner)]
[Route("api/orchards/{orchardId:guid}/operational-expenses")]
public sealed class OperationalExpensesController : ApiControllerBase
{
    [HttpGet(Name = "OperationalExpenses_GetList")]
    [ProducesResponseType(typeof(PaginatedList<OperationalExpenseResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(
        [FromRoute] Guid orchardId,
        [FromQuery] DateOnly? fromDate = null,
        [FromQuery] DateOnly? toDate = null,
        [FromQuery] ExpenseCategory? category = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new GetOperationalExpensesQuery(orchardId, fromDate, toDate, category, pageNumber, pageSize);
        return HandleResult(await Sender.Send(query, ct));
    }

    [HttpGet("{expenseId:guid}", Name = "OperationalExpenses_GetById")]
    [ProducesResponseType(typeof(OperationalExpenseResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid orchardId,
        [FromRoute] Guid expenseId,
        CancellationToken ct)
    {
        return HandleResult(await Sender.Send(new GetOperationalExpenseQuery(orchardId, expenseId), ct));
    }

    [HttpPut("{expenseId:guid}", Name = "OperationalExpenses_Correct")]
    [ActionName("Correct")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CorrectAsync(Guid orchardId, Guid expenseId,
        [FromBody] CorrectOperationalExpenseRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeOperationalExpenseCommand(
            orchardId, expenseId, request.Reason, request.RowVersion, request), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost("{expenseId:guid}/void", Name = "OperationalExpenses_Void")]
    [ActionName("Void")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> VoidAsync(Guid orchardId, Guid expenseId,
        [FromBody] VoidOperationalExpenseRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new ChangeOperationalExpenseCommand(
            orchardId, expenseId, request.Reason, request.RowVersion, null), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpPost(Name = "OperationalExpenses_Create")]
    [ProducesResponseType(typeof(CreateOperationalExpenseResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromRoute] Guid orchardId,
        [FromBody] CreateOperationalExpenseRequest request,
        CancellationToken ct)
    {
        var command = new CreateOperationalExpenseCommand(
            orchardId, request.ExpenseDate, request.Amount, request.Category, request.Note,
            request.RelatedCareTaskId, request.RelatedZoneId, request.RelatedCropSeasonId);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/orchards/{orchardId}/operational-expenses/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }
}
