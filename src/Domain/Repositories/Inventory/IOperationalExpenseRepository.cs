using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IOperationalExpenseRepository
{
    Task<OperationalExpense?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(OperationalExpense expense, CancellationToken ct = default);
}
