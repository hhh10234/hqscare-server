using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IOrchardSupplyRequestRepository
{
    Task<OrchardSupplyRequest?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<OrchardSupplyRequest?> GetWithDetailsByIdAsync(Guid id, CancellationToken ct = default);
    Task AddAsync(OrchardSupplyRequest request, CancellationToken ct = default);

    // Only a draft is ever removed; its items go with it.
    void Remove(OrchardSupplyRequest request);
    void MarkUpdated(OrchardSupplyRequest request);
}
