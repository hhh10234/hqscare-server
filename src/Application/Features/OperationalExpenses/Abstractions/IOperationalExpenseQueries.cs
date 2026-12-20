using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses;

public interface IOperationalExpenseQueries
{
    Task<PaginatedList<OperationalExpenseResponse>> GetPagedAsync(
        Guid orchardId,
        DateOnly? fromDate,
        DateOnly? toDate,
        ExpenseCategory? category,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<OperationalExpenseResponse?> GetByIdAsync(Guid orchardId, Guid expenseId, CancellationToken ct = default);
}
