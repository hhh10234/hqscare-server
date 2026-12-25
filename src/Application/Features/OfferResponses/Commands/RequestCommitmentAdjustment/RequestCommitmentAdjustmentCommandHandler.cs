using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Commitments.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Commands.RequestCommitmentAdjustment;

internal sealed class RequestCommitmentAdjustmentCommandHandler(CommitmentMutationGuard guard, IOfferResponseContext context,
    OfferNotifier notifier, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RequestCommitmentAdjustmentCommand, Result<CommitmentAdjustmentResultResponse>>
{
    public async Task<Result<CommitmentAdjustmentResultResponse>> Handle(RequestCommitmentAdjustmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct, allowClosedRequest: true);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var allocation = await context.GetAllocationForCommitmentAsync(commitment, ct);
        if (allocation is not { AcceptedQuantity: > 0m })
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(CommitmentAdjustmentErrors.NoAcceptedAllocation);
        }
        if (await context.HasPendingAdjustmentAsync(commitment.Id, ct))
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(CommitmentAdjustmentErrors.PendingExists);
        }
        var delivered = await context.GetCountedDeliveredAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct);
        var created = CommitmentAdjustmentRequest.Create(commitment.Id, commitment.CommittedQuantity, command.RequestedQuantity!.Value, delivered,
            command.Reason);
        if (created.IsFailure)
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(created.Error);
        }
        var request = created.Value;
        var now = clock.GetUtcNow();
        await context.AddAdjustmentAsync(request, ct);
        await histories.AddAsync(ChangeHistory.Create("CommitmentAdjustmentRequest", request.Id, "Create",
            "OutputCommitmentId,PreviousQuantity,RequestedQuantity,Reason", null,
            JsonSerializer.Serialize(new { request.OutputCommitmentId, request.PreviousQuantity, request.RequestedQuantity, request.Reason }), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        var orchard = allocation.MemberOrchard?.OrchardName ?? string.Empty;
        await notifier.ToCooperativeAsync("CommitmentAdjustmentRequested",
            OfferResponseMessage.AdjustmentRequested(orchard, request.PreviousQuantity, request.RequestedQuantity),
            "CommitmentAdjustmentRequest", request.Id, now, ct);
        return Result.Success(new CommitmentAdjustmentResultResponse(request.Id, request.Status, request.RequestedQuantity));
    }
}
