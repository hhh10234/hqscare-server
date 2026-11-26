using HQSCare.Application.Features.Allocations;

namespace HQSCare.Api.Controllers;

public sealed record ApplyAllocationBody(IReadOnlyList<AllocationPair> Pairs, string SnapshotToken, byte[] RowVersion,
    bool? ConfirmBelowTarget, bool? ConfirmAboveCommitment, string? Reason);
