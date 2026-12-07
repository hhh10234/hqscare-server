using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IProtocolAdoptionRepository
{
    Task<ProtocolAdoption?> GetByLifecycleAndOrchardAsync(
        Guid varietyLifecycleId,
        Guid memberOrchardId,
        CancellationToken ct = default);

    Task<IReadOnlyList<ProtocolAdoption>> GetByLifecycleIdAsync(
        Guid varietyLifecycleId,
        CancellationToken ct = default);

    Task AddAsync(ProtocolAdoption adoption, CancellationToken ct = default);

    Task AddRangeAsync(IReadOnlyList<ProtocolAdoption> adoptions, CancellationToken ct = default);
}
