using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IFindingRepository
{
    Task<Finding?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Finding?> GetWithObservationsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(Finding finding, CancellationToken ct = default);
    void TouchRowVersion(Finding finding, byte[] expectedRowVersion);
    Task<bool> HasCorrectiveTasksAsync(Guid id, CancellationToken ct) => Task.FromResult(true);
}
