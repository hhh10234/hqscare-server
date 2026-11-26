using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Commitments;

public interface ICommitmentMutationContext
{
    Guid? LockedContractId { get; }
    void PinLockedContract(Guid contractId);
    Task<Result<Guid>> ResolveContractAsync(Guid orchardId, IReadOnlyList<Guid> itemIds, Guid actorId, CancellationToken ct);
    Task<Guid?> ResolveSupplyItemAsync(Guid orchardId, Guid commitmentId, Guid actorId, CancellationToken ct);
    Task<IReadOnlyList<SupplyRequestItem>> LoadItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct);
}
