using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IChangeHistoryRepository
{
    Task AddAsync(ChangeHistory changeHistory, CancellationToken ct = default);
}
