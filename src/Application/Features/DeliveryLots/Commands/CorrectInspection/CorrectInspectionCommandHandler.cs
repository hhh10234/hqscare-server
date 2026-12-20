using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;

internal sealed class CorrectInspectionCommandHandler(IDeliveryLotRepository lots, IOutputContractRepository contracts,
    IInspectionMutationContext context, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<CorrectInspectionCommand, Result<InspectedDeliveryLotDto>>
{
    public async Task<Result<InspectedDeliveryLotDto>> Handle(CorrectInspectionCommand command, CancellationToken ct)
    {
        var lot = await lots.GetWithDetailsByIdAsync(command.DeliveryLotId, ct);
        if (lot?.SupplyRequestItem?.ContractItem is null)
        {
            return Result.Failure<InspectedDeliveryLotDto>(DeliveryLotErrors.NotFound(command.DeliveryLotId));
        }
        var contract = await contracts.GetByIdAsync(lot.SupplyRequestItem.ContractItem.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<InspectedDeliveryLotDto>(DeliveryLotErrors.NotFound(command.DeliveryLotId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<InspectedDeliveryLotDto>(OutputContract.NotOpenError(contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<InspectedDeliveryLotDto>(CommonErrors.ConcurrencyConflict);
        }
        var before = new { lot.AcceptedQuantity, lot.RejectedQuantity, lot.QualityResult, lot.Grade, lot.RejectionReason,
            lot.DowngradedQuantity, lot.ReturnedQuantity, lot.DestroyedQuantity, lot.DestructionReason, lot.InspectedAt, lot.InspectedBy };
        var now = clock.GetUtcNow();
        var corrected = lot.CorrectInspection(command.AcceptedQuantity!.Value, command.RejectedQuantity!.Value, command.QualityResult,
            now, actor.Id, command.Grade, command.RejectionReason,
            InspectDeliveryLotCommand.Disposition(command.DowngradedQuantity, command.ReturnedQuantity, command.DestroyedQuantity, command.DestructionReason),
            lot.SupplyRequestItem.DowngradedMemberPrice.HasValue, lot.SupplyRequestItem.ContractItem.Grade);
        if (corrected.IsFailure)
        {
            return Result.Failure<InspectedDeliveryLotDto>(corrected.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update", string.Join(',', corrected.Value),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { lot.AcceptedQuantity, lot.RejectedQuantity, lot.QualityResult, lot.Grade, lot.RejectionReason,
                lot.DowngradedQuantity, lot.ReturnedQuantity, lot.DestroyedQuantity, lot.DestructionReason, lot.InspectedAt, lot.InspectedBy }), command.Reason!.Trim(), actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        var ownerId = await context.GetOwnerAsync(lot.MemberOrchardId, ct);
        if (ownerId.HasValue)
        {
            // MSG-90: the owner learns the new result; the correction reason stays in the cooperative's history.
            await notifications.AddAsync(Notification.Create(ownerId.Value, "DeliveryInspectionCorrected",
                $"The inspection result of delivery lot {lot.LotCode} has been corrected: accepted {lot.AcceptedQuantity}, rejected {lot.RejectedQuantity}.",
                now, "DeliveryLot", lot.Id), ct);
        }
        return Result.Success(new InspectedDeliveryLotDto(lot.Id, lot.AcceptedQuantity!.Value, lot.RejectedQuantity!.Value, () => lot.RowVersion));
    }
}
