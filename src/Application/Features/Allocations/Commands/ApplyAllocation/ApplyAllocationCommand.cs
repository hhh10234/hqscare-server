using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;

public sealed record ApplyAllocationCommand(Guid OutputContractId, IReadOnlyList<AllocationPair> Pairs,
    string SnapshotToken, byte[] RowVersion, bool? ConfirmBelowTarget, bool? ConfirmAboveCommitment, string? Reason)
    : ICommand<Result<AllocationBatchResultDto>>, IContractMutationCommand;

public sealed record AllocationBatchResultDto(Guid ContractId, IReadOnlyList<AllocationPair> Pairs, int ChangedCount);
