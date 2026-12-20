using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;

internal sealed class RespondToAllocationCommandHandler(IOfferResponseContext context, OfferNotifier notifier,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RespondToAllocationCommand, Result<OfferResponseResultDto>>
{
    public async Task<Result<OfferResponseResultDto>> Handle(RespondToAllocationCommand command, CancellationToken ct)
    {
        var loaded = await context.GetOwnAllocationAsync(command.OrchardId, command.AllocationId, actor.Id, ct);
        if (loaded is null)
        {
            return Result.Failure<OfferResponseResultDto>(ContractAllocationErrors.NotFound(command.AllocationId));
        }
        if (loaded.ContractStatus != OutputContractStatus.Open)
        {
            return Result.Failure<OfferResponseResultDto>(OutputContract.NotOpenError(loaded.ContractStatus));
        }
        var allocation = loaded.Entity;
        if (!allocation.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<OfferResponseResultDto>(CommonErrors.ConcurrencyConflict);
        }
        var accept = command.Action == RespondToAllocationCommand.AcceptAction;
        var now = clock.GetUtcNow();
        var today = clock.GetVietnamToday();
        var responded = accept ? allocation.Accept(today, now) : allocation.Decline(command.Reason, today, now);
        if (responded.IsFailure)
        {
            return Result.Failure<OfferResponseResultDto>(responded.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("ContractAllocation", allocation.Id, "Update",
            "AllocatedQuantity,AcceptedQuantity,ResponseStatus,RespondedAt,DeclineReason", null,
            JsonSerializer.Serialize(new { allocation.AllocatedQuantity, allocation.AcceptedQuantity, allocation.ResponseStatus,
                allocation.RespondedAt, allocation.DeclineReason }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await notifier.ToCooperativeAsync(accept ? "AllocationAccepted" : "AllocationDeclined",
            accept ? OfferResponseMessage.AllocationAccepted(loaded.OrchardName, allocation.AcceptedQuantity)
                : OfferResponseMessage.AllocationDeclined(loaded.OrchardName), "ContractAllocation", allocation.Id, now, ct);
        return Result.Success(new OfferResponseResultDto(allocation.Id, allocation.ResponseStatus, allocation.AllocatedQuantity,
            allocation.AcceptedQuantity));
    }
}
