using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default);

    Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);
}
