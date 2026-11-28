using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IVarietyRepository
{
    Task<Variety?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
}
