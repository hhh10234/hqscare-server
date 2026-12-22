using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;

namespace HQSCare.Application.Features.OperationalExpenses.Queries.GetOperationalExpenses;

internal sealed class GetOperationalExpensesQueryHandler(
    IOrchardQueries orchardQueries,
    IOperationalExpenseQueries expenseQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetOperationalExpensesQuery, Result<PaginatedList<OperationalExpenseResponse>>>
{
    public async Task<Result<PaginatedList<OperationalExpenseResponse>>> Handle(
        GetOperationalExpensesQuery request,
        CancellationToken ct)
    {
        // Operational expenses are private to the orchard owner (GBR-102); 404 avoids leaking orchard existence.
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<PaginatedList<OperationalExpenseResponse>>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var page = await expenseQueries.GetPagedAsync(
            request.OrchardId,
            request.FromDate,
            request.ToDate,
            request.Category,
            request.PageNumber,
            request.PageSize,
            ct);

        return Result.Success(page);
    }
}
