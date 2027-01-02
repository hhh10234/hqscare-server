using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.DeliveryLots.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;

internal sealed class InspectDeliveryLotCommandHandler(IDeliveryLotRepository lots, IOutputContractRepository contracts,
    IInspectionMutationContext context, IChangeHistoryRepository histories, INotificationRepository notifications,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, IPhiComplianceQueries phiComplianceQueries)
    : IRequestHandler<InspectDeliveryLotCommand, Result<InspectedDeliveryLotResponse>>
{
    public async Task<Result<InspectedDeliveryLotResponse>> Handle(InspectDeliveryLotCommand command, CancellationToken ct)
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
        var acceptedQuantity = command.AcceptedQuantity!.Value;
        var rejectedQuantity = command.RejectedQuantity!.Value;
        var disposition = InspectDeliveryLotCommand.Disposition(command.DowngradedQuantity, command.ReturnedQuantity,
            command.DestroyedQuantity, command.DestructionReason);
        // GBR-124: a lot recorded before the item had a substandard price takes the one in force at its inspection.
        lot.AgreeDowngradedPrice(lot.SupplyRequestItem.DowngradedMemberPrice);
        var hasDowngradedPrice = lot.AgreedDowngradedPrice.HasValue;
        var validation = lot.ValidateInspection(acceptedQuantity, rejectedQuantity,
            command.QualityResult, command.RejectionReason, disposition, hasDowngradedPrice);
        if (validation.IsFailure)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(validation.Error);
        }

        if (acceptedQuantity > 0m)
        {
            var assessment = await phiComplianceQueries.AssessAsync(
                lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, lot.Id, null, ct);
            if (!assessment.PermitsAcceptance)
            {
                return Result.Failure<InspectedDeliveryLotResponse>(DeliveryPhiPolicy.HoldError(assessment));
            }
        }

        var ownerId = await context.GetOwnerAsync(lot.MemberOrchardId, ct);
        var now = clock.GetUtcNow();
        var inspected = lot.Inspect(acceptedQuantity, rejectedQuantity, command.QualityResult,
            now, actor.Id, command.Grade, command.RejectionReason, disposition, hasDowngradedPrice, lot.SupplyRequestItem.ContractItem.Grade);
        if (inspected.IsFailure)
        {
            return Result.Failure<InspectedDeliveryLotResponse>(inspected.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update", "Status,AcceptedQuantity,RejectedQuantity,QualityResult,Grade,RejectionReason,RejectionDisposition,InspectedAt,InspectedBy",
            JsonSerializer.Serialize(new { Status = DeliveryLotStatus.Received }),
            JsonSerializer.Serialize(new { lot.Status, lot.AcceptedQuantity, lot.RejectedQuantity, lot.QualityResult, lot.Grade,
                lot.RejectionReason, lot.DowngradedQuantity, lot.ReturnedQuantity, lot.DestroyedQuantity, lot.DestructionReason,
                lot.InspectedAt, lot.InspectedBy }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (ownerId.HasValue)
        {
            await notifications.AddAsync(Notification.Create(ownerId.Value, "DeliveryInspected", "Your delivery lot has been inspected.", now,
                "DeliveryLot", lot.Id), ct);
        }
        return Result.Success(new InspectedDeliveryLotResponse(lot.Id, lot.AcceptedQuantity!.Value, lot.RejectedQuantity!.Value, () => lot.RowVersion));
    }
}
