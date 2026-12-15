using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts;

// UC-088 persistence; every mutation runs inside the contract transaction.
public interface IContractAmendmentStore
{
    // Usage facts for every item of the contract (H6, MSG-14, MSG-96).
    Task<IReadOnlyDictionary<Guid, ContractItemUsage>> GetItemUsageAsync(Guid contractId, CancellationToken ct);

    Task AddAsync(ContractAmendment amendment, CancellationToken ct);

    // RequestCodes of Published or Closed supply requests that contain the given contract items (AMENDMENT-v0.6 §6).
    Task<IReadOnlyList<string>> GetVisibleRequestCodesAsync(IReadOnlyList<Guid> contractItemIds, CancellationToken ct);

    // Stages an OutputContractAmended job for orchard owners holding an active commitment or a positive allocation
    // on supply request items of the given contract items. No job is staged when nobody qualifies.
    Task StageAmendedRecipientsAsync(Guid contractId, IReadOnlyList<Guid> contractItemIds, Guid actorId, DateTimeOffset occurredAt,
        string message, CancellationToken ct);
}

public interface IContractAmendmentQueries
{
    Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct);
    Task<PaginatedList<ContractAmendmentDto>> GetPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct);
}
