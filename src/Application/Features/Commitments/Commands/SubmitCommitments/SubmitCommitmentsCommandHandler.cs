using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

internal sealed class SubmitCommitmentsCommandHandler(ICommitmentMutationContext context, IOutputCommitmentRepository commitments,
    IOutputContractRepository contracts, IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<SubmitCommitmentsCommand, Result<CommitmentBatchResultResponse>>
{
    public async Task<Result<CommitmentBatchResultResponse>> Handle(SubmitCommitmentsCommand command, CancellationToken ct)
    {
        // Reauthorize/reload after the parent contract lock; the pre-lock lookup is not trusted state.
        var parent = await context.ResolveContractAsync(command.OrchardId, ((HQSCare.Application.Common.Messaging.ICommitmentMutationCommand)command).SupplyRequestItemIds, actor.Id, ct);
        if (parent.IsFailure)
        {
            return Result.Failure<CommitmentBatchResultResponse>(parent.Error);
        }
        if (context.LockedContractId != parent.Value)
        {
            return Result.Failure<CommitmentBatchResultResponse>(CommonErrors.ConcurrencyConflict);
        }
        var contract = await contracts.GetByIdAsync(parent.Value, ct);
        if (contract is null)
        {
            return Result.Failure<CommitmentBatchResultResponse>(OutputContractErrors.NotFound(parent.Value));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<CommitmentBatchResultResponse>(OutputContract.NotOpenError(contract.Status));
        }
        var items = await context.LoadItemsAsync(((HQSCare.Application.Common.Messaging.ICommitmentMutationCommand)command).SupplyRequestItemIds, ct);
        var today = clock.GetVietnamToday();
        var now = clock.GetUtcNow();
        var added = new List<OutputCommitment>();
        foreach (var input in command.Items)
        {
            var item = items.SingleOrDefault(i => i.Id == input.SupplyRequestItemId && i.OrchardSupplyRequest!.OutputContractId == parent.Value &&
                i.OrchardSupplyRequest.Status != SupplyRequestStatus.Draft);
            if (item is null)
            {
                return Result.Failure<CommitmentBatchResultResponse>(OutputCommitmentErrors.NotFound(Guid.Empty));
            }
            if (item.OrchardSupplyRequest!.Status == SupplyRequestStatus.Closed)
            {
                return Result.Failure<CommitmentBatchResultResponse>(OutputCommitmentErrors.SupplyRequestClosed);
            }
            // AMENDMENT-v0.8 B1 (GBR-140): no new commitment after the cooperative closed registration.
            if (item.OrchardSupplyRequest.RegistrationClosed)
            {
                return Result.Failure<CommitmentBatchResultResponse>(OfferResponseErrors.CommitmentRegistrationClosed);
            }
            if (input.TermsVersion is { } presented && presented != item.TermsVersion)
            {
                return Result.Failure<CommitmentBatchResultResponse>(OutputCommitmentErrors.TermsChanged);
            }
            var created = OutputCommitment.Create(command.OrchardId, item.Id, input.Quantity!.Value, today, now, item.ResponseDeadline, input.Notes,
                terms: item.CurrentCommitmentTerms);
            if (created.IsFailure)
            {
                return Result.Failure<CommitmentBatchResultResponse>(created.Error);
            }
            if (!command.ConfirmAboveExpectedYield &&
                await context.ExceedsExpectedYieldAsync(command.OrchardId, item.Id, input.Quantity.Value, null, ct))
            {
                return Result.Failure<CommitmentBatchResultResponse>(OutputCommitmentErrors.AboveExpectedYield);
            }
            added.Add(created.Value);
        }
        await commitments.AddRangeAsync(added, ct);
        await histories.AddRangeAsync(added.Select(commitment => ChangeHistory.Create("OutputCommitment", commitment.Id, "Create",
            "MemberOrchardId,SupplyRequestItemId,CommittedQuantity,Notes,AcceptedTermsVersion", null,
            JsonSerializer.Serialize(new { commitment.MemberOrchardId, commitment.SupplyRequestItemId, commitment.CommittedQuantity, commitment.Notes,
                commitment.AcceptedTermsVersion }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp)), ct);
        return Result.Success(new CommitmentBatchResultResponse(added.Select(CommitmentMutationResponse.From).ToArray()));
    }
}
