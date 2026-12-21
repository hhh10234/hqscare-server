using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OperationalExpenseRepository(ApplicationDbContext context)
    : IOperationalExpenseRepository
{
    public async Task<OperationalExpense?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.OperationalExpenses.AsTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(OperationalExpense expense, CancellationToken ct = default)
    {
        await context.OperationalExpenses.AddAsync(expense, ct);
    }
}
