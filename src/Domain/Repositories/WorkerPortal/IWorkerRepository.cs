using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IWorkerRepository
{
    Task<Worker?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Worker?> GetByPhoneNumberAsync(Guid memberOrchardId, string phoneNumber, CancellationToken ct = default);
    Task<bool> ExistsByPhoneNumberAsync(Guid memberOrchardId, string phoneNumber, CancellationToken ct = default);
    Task AddAsync(Worker worker, CancellationToken ct = default);
}
