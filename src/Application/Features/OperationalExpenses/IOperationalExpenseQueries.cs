using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalExpenses.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalExpenses;

public interface IOperationalExpenseQueries
{
    Task<PaginatedList<OperationalExpenseDto>> GetPagedAsync(
        Guid orchardId,
        DateOnly? fromDate,
        DateOnly? toDate,
        ExpenseCategory? category,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<OperationalExpenseDto?> GetByIdAsync(Guid orchardId, Guid expenseId, CancellationToken ct = default);
}
