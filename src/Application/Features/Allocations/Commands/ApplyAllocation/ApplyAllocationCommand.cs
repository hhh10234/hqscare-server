using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;

public sealed record ApplyAllocationCommand(Guid OutputContractId, IReadOnlyList<AllocationPair> Pairs,
    string SnapshotToken, byte[] RowVersion, bool? ConfirmBelowTarget, bool? ConfirmAboveCommitment, string? Reason, bool? ConfirmAboveTarget = null)
    : ICommand<Result<AllocationBatchResultResponse>>, IContractMutationCommand;
