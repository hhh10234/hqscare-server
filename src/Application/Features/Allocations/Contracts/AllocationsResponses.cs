using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.Features.Allocations.Contracts;

public sealed record AllocationBatchResultResponse(Guid ContractId, IReadOnlyList<AllocationPair> Pairs, int ChangedCount);

public sealed record AllocationPreviewResponse(Guid ContractId, byte[] RowVersion, string SnapshotToken,
    IReadOnlyList<AllocationPair> Pairs, IReadOnlyList<AllocationWarning> Warnings);
