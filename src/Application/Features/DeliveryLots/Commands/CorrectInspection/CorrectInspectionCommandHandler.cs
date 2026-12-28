using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;
using HQSCare.Application.Features.DeliveryLots.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;

internal sealed class CorrectInspectionCommandHandler(IDeliveryLotRepository lots, IOutputContractRepository contracts,
    IInspectionMutationContext context, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, IPhiComplianceQueries phiComplianceQueries)
    : IRequestHandler<CorrectInspectionCommand, Result<InspectedDeliveryLotResponse>>
{
    public async Task<Result<InspectedDeliveryLotResponse>> Handle(CorrectInspectionCommand command, CancellationToken ct)
    {
        var lot = await lots.GetWithDetailsByIdAsync(command.DeliveryLotId, ct);
        if (lot?.SupplyRequestItem?.ContractItem is null)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(DeliveryLotErrors.NotFound(command.DeliveryLotId));
        }
        var contract = await contracts.GetByIdAsync(lot.SupplyRequestItem.ContractItem.OutputContractId, ct);
        if (contract is null)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(DeliveryLotErrors.NotFound(command.DeliveryLotId));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(OutputContract.NotOpenError(contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<InspectedDeliveryLotResponse>(CommonErrors.ConcurrencyConflict);
        }
        var before = new { lot.AcceptedQuantity, lot.RejectedQuantity, lot.QualityResult, lot.Grade, lot.RejectionReason,
            lot.DowngradedQuantity, lot.ReturnedQuantity, lot.DestroyedQuantity, lot.DestructionReason, lot.InspectedAt, lot.InspectedBy };
        var now = clock.GetUtcNow();
        lot.AgreeDowngradedPrice(lot.SupplyRequestItem.DowngradedMemberPrice);
        var corrected = lot.CorrectInspection(command.AcceptedQuantity!.Value, command.RejectedQuantity!.Value, command.QualityResult,
            now, actor.Id, command.Grade, command.RejectionReason,
            InspectDeliveryLotCommand.Disposition(command.DowngradedQuantity, command.ReturnedQuantity, command.DestroyedQuantity, command.DestructionReason),
            lot.AgreedDowngradedPrice.HasValue, lot.SupplyRequestItem.ContractItem.Grade,
            await context.GetShippedQuantityAsync(lot.Id, ct));
        if (corrected.IsFailure)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(corrected.Error);
        }
        if (lot.AcceptedQuantity > before.AcceptedQuantity)
        {
            var assessment = await phiComplianceQueries.AssessAsync(
                lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, lot.Id, null, ct);
            if (!assessment.PermitsAcceptance)
            {
                return Result.Failure<InspectedDeliveryLotResponse>(DeliveryPhiPolicy.HoldError(assessment));
            }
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
        return Result.Success(new InspectedDeliveryLotResponse(lot.Id, lot.AcceptedQuantity!.Value, lot.RejectedQuantity!.Value, () => lot.RowVersion));
    }
}
