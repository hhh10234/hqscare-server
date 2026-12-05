using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;

internal sealed class UpdateDeliveryLotCommandHandler(IDeliveryMutationContext context, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<UpdateDeliveryLotCommand, Result<DeliveryLotMutationDto>>
{
    public async Task<Result<DeliveryLotMutationDto>> Handle(UpdateDeliveryLotCommand command, CancellationToken ct)
    {
        var loaded = await context.LoadLotAsync(command.DeliveryLotId, actor.Id, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationDto>(loaded.Error);
        }
        var source = loaded.Value;
        var lot = source.Lot;
        if (source.Contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLotMutationDto>(OutputContract.NotOpenError(source.Contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<DeliveryLotMutationDto>(CommonErrors.ConcurrencyConflict);
        }
        if (lot.Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure<DeliveryLotMutationDto>(DeliveryLotErrors.NotEditable);
        }
        var quantity = command.DeliveredQuantity!.Value;
        if (source.Supplementary is not null)
        {
            if (source.SupplementaryDeliveredByOthers + quantity > source.Supplementary.AdditionalQuantity)
            {
                return Result.Failure<DeliveryLotMutationDto>(DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuota);
            }
        }
        else
        {
            var allocationCheck = DeliveryAllocationRule.Check(source.Allocation, source.OrchardDeliveredByOthers, quantity, command.ConfirmAboveAllocation);
            if (allocationCheck.IsFailure)
            {
                return Result.Failure<DeliveryLotMutationDto>(allocationCheck.Error);
            }
        }
        var before = new { lot.DeliveredQuantity, lot.DeliveryDate, lot.DeliveryInformation, lot.DeliveryTripReference };
        var updated = lot.Update(quantity, command.DeliveryDate!.Value, command.DeliveryInformation, command.DeliveryTripReference);
        if (updated.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationDto>(updated.Error);
        }
        var now = clock.GetUtcNow();
        var reason = command.Reason!.Trim();
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update", string.Join(',', updated.Value),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { lot.DeliveredQuantity, lot.DeliveryDate, lot.DeliveryInformation, lot.DeliveryTripReference }),
            reason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await context.StageDeliveryChangedRecipientsAsync(lot.Id, actor.Id, now, DeliveryLotChangeMessage.Updated(lot, updated.Value, reason), ct);
        return Result.Success(new DeliveryLotMutationDto(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
