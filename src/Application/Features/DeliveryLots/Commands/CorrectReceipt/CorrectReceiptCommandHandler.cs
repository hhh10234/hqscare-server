using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectReceipt;

internal sealed class CorrectReceiptCommandHandler(IDeliveryLotRepository lots, IOutputContractRepository contracts,
    IInspectionMutationContext context, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CorrectReceiptCommand, Result<DeliveryLotMutationResponse>>
{
    public async Task<Result<DeliveryLotMutationResponse>> Handle(CorrectReceiptCommand command, CancellationToken ct)
    {
        var loaded = await ReceiptLoader.LoadAsync(lots, contracts, command.DeliveryLotId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(loaded.Error);
        }
        var lot = loaded.Value;
        var before = new { lot.ReceivedQuantity, lot.WeighingNote, lot.ReceiptAcknowledgedAt, lot.ReceiptDisputeReason };
        var now = clock.GetUtcNow();
        var corrected = lot.CorrectReceipt(command.ReceivedQuantity!.Value, command.WeighingNote, now, actor.Id);
        if (corrected.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(corrected.Error);
        }
        var withinHarvest = await context.CheckWeighingAgainstHarvestAsync(lot, before.ReceivedQuantity!.Value, ct);
        if (withinHarvest.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(withinHarvest.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update", string.Join(',', corrected.Value),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { lot.ReceivedQuantity, lot.WeighingNote, lot.ReceiptAcknowledgedAt, lot.ReceiptDisputeReason }),
            command.Reason!.Trim(), actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await ReceiptLoader.NotifyOwnerAsync(context, notifications, lot, now, ct);
        return Result.Success(new DeliveryLotMutationResponse(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
