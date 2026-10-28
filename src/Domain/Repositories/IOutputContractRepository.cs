using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IOutputContractRepository
{
    Task<OutputContract?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<OutputContract?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(OutputContract contract, CancellationToken ct = default);
}
