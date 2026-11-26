using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IOutputCommitmentRepository
{
    Task AddRangeAsync(IReadOnlyList<OutputCommitment> commitments, CancellationToken ct);
    Task<OutputCommitment?> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct);
}
