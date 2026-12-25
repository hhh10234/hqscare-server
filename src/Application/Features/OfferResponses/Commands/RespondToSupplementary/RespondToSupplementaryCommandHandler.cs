using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToSupplementary;

internal sealed class RespondToSupplementaryCommandHandler(IOfferResponseContext context, OfferNotifier notifier,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RespondToSupplementaryCommand, Result<OfferResultResponse>>
{
    public async Task<Result<OfferResultResponse>> Handle(RespondToSupplementaryCommand command, CancellationToken ct)
    {
        var loaded = await context.GetOwnSupplementaryAsync(command.OrchardId, command.SupplementaryRequestId, actor.Id, ct);
        if (loaded is null)
        {
            return Result.Failure<OfferResultResponse>(SupplementaryRequestErrors.NotFound(command.SupplementaryRequestId));
        }
        if (loaded.ContractStatus != OutputContractStatus.Open)
        {
            return Result.Failure<OfferResultResponse>(OutputContract.NotOpenError(loaded.ContractStatus));
        }
        var request = loaded.Entity;
        // The cooperative may have corrected the quantity or the deadline since the orchard read them.
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<OfferResultResponse>(CommonErrors.ConcurrencyConflict);
        }
        var accept = command.Action == RespondToAllocationCommand.AcceptAction;
        var now = clock.GetUtcNow();
        var today = clock.GetVietnamToday();
        var responded = accept ? request.Accept(today, now) : request.Decline(command.Reason, today, now);
        if (responded.IsFailure)
        {
            return Result.Failure<OfferResultResponse>(responded.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("SupplementaryRequest", request.Id, "Update", "ResponseStatus,RespondedAt,DeclineReason", null,
            JsonSerializer.Serialize(new { request.ResponseStatus, request.RespondedAt, request.DeclineReason }), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await notifier.ToCooperativeAsync(accept ? "SupplementaryAccepted" : "SupplementaryDeclined",
            accept ? OfferResponseMessage.SupplementaryAccepted(loaded.OrchardName) : OfferResponseMessage.SupplementaryDeclined(loaded.OrchardName),
            "SupplementaryRequest", request.Id, now, ct);
        var accepted = request.ResponseStatus == OfferResponseStatus.Accepted ? request.AdditionalQuantity : 0m;
        return Result.Success(new OfferResultResponse(request.Id, request.ResponseStatus, request.AdditionalQuantity, accepted));
    }
}
