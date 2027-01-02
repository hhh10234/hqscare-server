using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;

internal sealed class ReceiveDeliveryLotCommandHandler(IDeliveryLotRepository lots, IOutputContractRepository contracts,
    IInspectionMutationContext context, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<ReceiveDeliveryLotCommand, Result<DeliveryLotMutationResponse>>
{
    public async Task<Result<DeliveryLotMutationResponse>> Handle(ReceiveDeliveryLotCommand command, CancellationToken ct)
    {
        var loaded = await ReceiptLoader.LoadAsync(lots, contracts, command.DeliveryLotId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(loaded.Error);
        }
        var lot = loaded.Value;
        var now = clock.GetUtcNow();
        var received = lot.Receive(command.ReceivedQuantity!.Value, command.WeighingNote, now, actor.Id);
        if (received.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(received.Error);
        }
        var withinHarvest = await context.CheckWeighingAgainstHarvestAsync(lot, lot.DeliveredQuantity, ct);
        if (withinHarvest.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(withinHarvest.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "StatusChange", "Status,ReceivedQuantity,WeighingNote,ReceivedAt,ReceivedBy",
            JsonSerializer.Serialize(new { Status = DeliveryLotStatus.Delivered }),
            JsonSerializer.Serialize(new { lot.Status, lot.ReceivedQuantity, lot.WeighingNote, lot.ReceivedAt, lot.ReceivedBy }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await ReceiptLoader.NotifyOwnerAsync(context, notifications, lot, now, ct);
        return Result.Success(new DeliveryLotMutationResponse(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
