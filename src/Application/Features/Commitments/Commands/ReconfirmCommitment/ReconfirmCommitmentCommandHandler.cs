using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Common;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Commands.ReconfirmCommitment;

internal sealed class ReconfirmCommitmentCommandHandler(CommitmentMutationGuard guard, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<ReconfirmCommitmentCommand, Result<CommitmentMutationResponse>>
{
    public async Task<Result<CommitmentMutationResponse>> Handle(ReconfirmCommitmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct, allowAwaitingOnClosed: true);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var item = commitment.SupplyRequestItem!;
        var previousQuantity = commitment.CommittedQuantity;
        var previous = Snapshot(commitment);
        var quantityChanges = command.Quantity is { } requested && requested != previousQuantity;
        // F5: reconfirming terms stays open after registration closes; only a quantity change is blocked.
        var blocked = await guard.CheckQuantityChangeAsync(commitment, quantityChanges, ct);
        if (blocked.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(blocked.Error);
        }
        if (command.Quantity is { } raised && raised > previousQuantity)
        {
            var yield = await guard.CheckExpectedYieldAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, raised,
                commitment.Id, command.ConfirmAboveExpectedYield, ct);
            if (yield.IsFailure)
            {
                return Result.Failure<CommitmentMutationResponse>(yield.Error);
            }
        }
        var hasActiveLots = quantityChanges && await guard.HasActiveLotsAsync(commitment, ct);
        var now = clock.GetUtcNow();
        var result = commitment.Reconfirm(command.TermsVersion!.Value, item.CurrentCommitmentTerms, command.Quantity, clock.GetVietnamToday(), now,
            item.ResponseDeadline, item.OrchardSupplyRequest?.Status == SupplyRequestStatus.Closed, hasActiveLots);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        // The ChangeHistory CHECK accepts only Create/Update/Delete/StatusChange, so a reconfirmation is an Update (GBR-13).
        var fields = commitment.CommittedQuantity != previousQuantity
            ? "AcceptedTermsVersion,AcceptedQualityCriteria,AcceptedMemberPurchasePrice,AcceptedServiceFeePerUnit,CommittedQuantity,CommitmentDate,CommittedAt"
            : "AcceptedTermsVersion,AcceptedQualityCriteria,AcceptedMemberPurchasePrice,AcceptedServiceFeePerUnit";
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Update", fields, previous, Snapshot(commitment), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (commitment.CommittedQuantity != previousQuantity)
        {
            await guard.NotifyIfAllocatedAsync(commitment, now,
                allocation => CommitmentChangeMessage.Revised(allocation, previousQuantity, commitment.CommittedQuantity, null), ct);
        }
        return Result.Success(CommitmentMutationResponse.From(commitment));
    }

    private static string Snapshot(OutputCommitment commitment) => JsonSerializer.Serialize(new
    {
        commitment.AcceptedTermsVersion, commitment.AcceptedQualityCriteria, commitment.AcceptedMemberPurchasePrice, commitment.AcceptedServiceFeePerUnit,
        commitment.CommittedQuantity
    });
}
