using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IRevenueTransactionRepository
{
    Task<RevenueTransaction?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(RevenueTransaction transaction, CancellationToken ct = default);
}
