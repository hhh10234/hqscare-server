using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ICareTaskRepository
{
    Task<CareTask?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<CareTask?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> HasActiveTasksByFindingIdAsync(Guid findingId, CancellationToken ct = default);
    Task AddAsync(CareTask careTask, CancellationToken ct = default);
}
