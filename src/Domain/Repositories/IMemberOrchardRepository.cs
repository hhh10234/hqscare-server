using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion);
}
