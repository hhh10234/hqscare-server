using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;

internal sealed class CancelDeliveryLotCommandHandler(IDeliveryMutationContext context, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CancelDeliveryLotCommand, Result<DeliveryLotMutationDto>>
{
    public async Task<Result<DeliveryLotMutationDto>> Handle(CancelDeliveryLotCommand command, CancellationToken ct)
    {
        var loaded = await context.LoadLotAsync(command.DeliveryLotId, actor.Id, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationDto>(loaded.Error);
        }
        var lot = loaded.Value.Lot;
        var contract = loaded.Value.Contract;
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLotMutationDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<DeliveryLotMutationDto>(CommonErrors.ConcurrencyConflict);
        }
        var now = clock.GetUtcNow();
        var reason = command.Reason!.Trim();
        var cancelled = lot.Cancel(reason, now);
        if (cancelled.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationDto>(cancelled.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "StatusChange", "Status,CancellationReason,CancelledAt",
            JsonSerializer.Serialize(new { Status = DeliveryLotStatus.Delivered }),
            JsonSerializer.Serialize(new { lot.Status, lot.CancellationReason, lot.CancelledAt }),
            reason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await context.StageDeliveryChangedRecipientsAsync(lot.Id, actor.Id, now, DeliveryLotChangeMessage.Cancelled(lot, reason), ct);
        return Result.Success(new DeliveryLotMutationDto(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
