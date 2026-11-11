using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpense;

internal sealed class GetOperationalExpenseQueryHandler(
    IOrchardQueries orchardQueries,
    IOperationalExpenseQueries expenseQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOperationalExpenseQuery, Result<OperationalExpenseDto>>
{
    public async Task<Result<OperationalExpenseDto>> Handle(
        GetOperationalExpenseQuery request,
        CancellationToken ct)
    {
        // Operational expenses are private to the orchard owner (GBR-102); 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<OperationalExpenseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var expense = await expenseQueries.GetByIdAsync(request.OrchardId, request.ExpenseId, ct);
        if (expense is null)
        {
            return Result.Failure<OperationalExpenseDto>(OperationalExpenseErrors.NotFound(request.ExpenseId));
        }

        return Result.Success(expense);
    }
}
