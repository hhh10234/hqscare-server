using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.RespondToReceipt;

internal sealed class RespondToReceiptCommandHandler(IDeliveryMutationContext context, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<RespondToReceiptCommand, Result<DeliveryLotMutationResponse>>
{
    public async Task<Result<DeliveryLotMutationResponse>> Handle(RespondToReceiptCommand command, CancellationToken ct)
    {
        var loaded = await context.LoadLotAsync(command.DeliveryLotId, actor.Id, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(loaded.Error);
        }
        var lot = loaded.Value.Lot;
        if (loaded.Value.Contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLotMutationResponse>(OutputContract.NotOpenError(loaded.Value.Contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<DeliveryLotMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        var acknowledge = command.Action == RespondToReceiptCommand.AcknowledgeAction;
        var now = clock.GetUtcNow();
        var responded = lot.RespondToReceipt(acknowledge, command.Reason, now);
        if (responded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(responded.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update",
            acknowledge ? "ReceiptAcknowledgedAt" : "ReceiptDisputeReason,ReceiptDisputedAt", null,
            JsonSerializer.Serialize(new { lot.ReceiptAcknowledgedAt, lot.ReceiptDisputeReason, lot.ReceiptDisputedAt }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (!acknowledge)
        {
            // MSG-106: owner-written text going to the cooperative, like MSG-89.
            await context.StageDeliveryChangedRecipientsAsync(lot.Id, actor.Id, now, DeliveryLotChangeMessage.ReceiptDisputed(lot), ct);
        }
        return Result.Success(new DeliveryLotMutationResponse(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
