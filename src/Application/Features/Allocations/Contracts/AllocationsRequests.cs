using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.Features.Allocations.Contracts;

public sealed record AllocationPreviewRequest(IReadOnlyList<AllocationPair> Pairs);

public sealed record ApplyAllocationRequest(IReadOnlyList<AllocationPair> Pairs, string SnapshotToken, byte[] RowVersion,
    bool? ConfirmBelowTarget, bool? ConfirmAboveCommitment, string? Reason, bool? ConfirmAboveTarget = null);
