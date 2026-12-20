using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ICareActionRepository
{
    Task<CareAction?> GetByIdWithOwnershipGraphAsync(Guid id, CancellationToken ct = default);
}
