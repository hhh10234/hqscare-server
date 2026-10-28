using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class RevenueTransactionRepository(ApplicationDbContext context)
    : IRevenueTransactionRepository
{
    public async Task<RevenueTransaction?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.RevenueTransactions
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task AddAsync(RevenueTransaction transaction, CancellationToken ct = default)
    {
        await context.RevenueTransactions.AddAsync(transaction, ct);
    }
}
