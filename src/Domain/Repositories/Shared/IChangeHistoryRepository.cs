using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IChangeHistoryRepository
{
    Task AddAsync(ChangeHistory history, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<ChangeHistory> histories, CancellationToken ct = default);
}
