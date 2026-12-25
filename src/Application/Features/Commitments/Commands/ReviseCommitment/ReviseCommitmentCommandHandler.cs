using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Commitments.Common;

namespace HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;

internal sealed class ReviseCommitmentCommandHandler(CommitmentMutationGuard guard, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<ReviseCommitmentCommand, Result<CommitmentMutationResponse>>
{
    public async Task<Result<CommitmentMutationResponse>> Handle(ReviseCommitmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var blocked = await guard.CheckQuantityChangeAsync(commitment, command.Quantity!.Value != commitment.CommittedQuantity, ct);
        if (blocked.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(blocked.Error);
        }
        if (command.Quantity.Value > commitment.CommittedQuantity)
        {
            var yield = await guard.CheckExpectedYieldAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, command.Quantity.Value,
                commitment.Id, command.ConfirmAboveExpectedYield, ct);
            if (yield.IsFailure)
            {
                return Result.Failure<CommitmentMutationResponse>(yield.Error);
            }
        }
        var previousQuantity = commitment.CommittedQuantity;
        var previousVersion = commitment.AcceptedTermsVersion;
        var previous = JsonSerializer.Serialize(new { commitment.CommittedQuantity, commitment.Notes, commitment.AcceptedTermsVersion });
        var now = clock.GetUtcNow();
        var item = commitment.SupplyRequestItem!;
        var result = commitment.Revise(command.Quantity!.Value, clock.GetVietnamToday(), now, item.ResponseDeadline, command.Notes,
            item.CurrentCommitmentTerms, command.TermsVersion);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        var fields = commitment.AcceptedTermsVersion != previousVersion
            ? "CommittedQuantity,Notes,CommitmentDate,CommittedAt,AcceptedTermsVersion"
            : "CommittedQuantity,Notes,CommitmentDate,CommittedAt";
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Update", fields,
            previous, JsonSerializer.Serialize(new { commitment.CommittedQuantity, commitment.Notes, commitment.AcceptedTermsVersion }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (commitment.CommittedQuantity != previousQuantity)
        {
            await guard.NotifyIfAllocatedAsync(commitment, now,
                allocation => CommitmentChangeMessage.Revised(allocation, previousQuantity, commitment.CommittedQuantity, command.Reason), ct);
        }
        return Result.Success(CommitmentMutationResponse.From(commitment));
    }
}
