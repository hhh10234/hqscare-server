using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;

internal sealed class ApplyAllocationCommandHandler(IAllocationPreviewService snapshots, IContractAllocationRepository allocations,
    IChangeHistoryRepository histories, INotificationRepository notifications, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<ApplyAllocationCommand, Result<AllocationBatchResultResponse>>
{
    public async Task<Result<AllocationBatchResultResponse>> Handle(ApplyAllocationCommand command, CancellationToken ct)
    {
        var validated = await snapshots.ValidateSnapshotAsync(command.OutputContractId, command.Pairs, command.SnapshotToken, command.RowVersion, ct);
        if (validated.IsFailure)
        {
            return Result.Failure<AllocationBatchResultResponse>(validated.Error);
        }
        var patch = validated.Value;
        if (patch.Warnings.Any(w => w.Code == "ContractAllocation.BelowTarget") && command.ConfirmBelowTarget != true ||
            patch.Warnings.Any(w => w.Code == "ContractAllocation.AboveCommitment") && command.ConfirmAboveCommitment != true ||
            patch.Warnings.Any(w => w.Code == AllocationPatchCalculator.AboveTarget) && command.ConfirmAboveTarget != true)
        {
            return Result.Failure<AllocationBatchResultResponse>(ContractAllocationErrors.ConfirmationRequired);
        }
        if (patch.ChangedPairs.Count == 0)
        {
            return Result.Success(new AllocationBatchResultResponse(command.OutputContractId, patch.FinalPairs, 0));
        }
        var existing = await allocations.GetForContractAsync(command.OutputContractId, ct);
        var owners = await allocations.GetOwnersAsync(patch.ChangedPairs.Select(p => p.MemberOrchardId).Distinct().ToArray(), ct);
        if (patch.ChangedPairs.Any(p => !owners.ContainsKey(p.MemberOrchardId)))
        {
            return Result.Failure<AllocationBatchResultResponse>(ContractAllocationErrors.NotFound(Guid.Empty));
        }
        var added = new List<ContractAllocation>();
        var audit = new List<ChangeHistory>();
        var notices = new List<Notification>();
        var now = clock.GetUtcNow();
        foreach (var pair in patch.ChangedPairs)
        {
            var allocation = existing.SingleOrDefault(a => a.SupplyRequestItemId == pair.SupplyRequestItemId && a.MemberOrchardId == pair.MemberOrchardId);
            var previous = allocation?.AllocatedQuantity;
            if (allocation is null)
            {
                // AMENDMENT-v0.8 B2: a new allocation waits for the orchard's answer.
                var created = ContractAllocation.Propose(pair.MemberOrchardId, pair.SupplyRequestItemId, pair.Quantity, clock.GetVietnamToday());
                if (created.IsFailure)
                {
                    return Result.Failure<AllocationBatchResultResponse>(created.Error);
                }
                allocation = created.Value;
                added.Add(allocation);
            }
            else
            {
                var revised = allocation.Offer(pair.Quantity, clock.GetVietnamToday());
                if (revised.IsFailure)
                {
                    return Result.Failure<AllocationBatchResultResponse>(revised.Error);
                }
            }
            audit.Add(ChangeHistory.Create("ContractAllocation", allocation.Id, previous is null ? "Create" : "Update", "AllocatedQuantity,AcceptedQuantity,ResponseStatus,ResponseDeadline,AllocationDate",
                previous is null ? null : JsonSerializer.Serialize(new { AllocatedQuantity = previous }),
                JsonSerializer.Serialize(new { allocation.AllocatedQuantity, allocation.AcceptedQuantity, allocation.ResponseStatus,
                    allocation.ResponseDeadline, allocation.AllocationDate }), command.Reason,
                actor.Id, ActorType.User, now, clientIp: ip.ClientIp));
            notices.Add(allocation.ResponseStatus == OfferResponseStatus.Pending
                ? Notification.Create(owners[pair.MemberOrchardId], "AllocationOffered",
                    "A supply allocation awaits your response within 2 days.", now, "ContractAllocation", allocation.Id)
                : Notification.Create(owners[pair.MemberOrchardId], "AllocationChanged", "Your supply allocation has changed.", now,
                    "ContractAllocation", allocation.Id));
        }
        await allocations.AddRangeAsync(added, ct);
        await histories.AddRangeAsync(audit, ct);
        await notifications.AddRangeAsync(notices, ct);
        return Result.Success(new AllocationBatchResultResponse(command.OutputContractId, patch.FinalPairs, patch.ChangedPairs.Count));
    }
}
