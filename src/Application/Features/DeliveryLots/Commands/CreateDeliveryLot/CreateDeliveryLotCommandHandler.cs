using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.DeliveryLots.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.DeliveryLots.Validation;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;

internal sealed class CreateDeliveryLotCommandHandler(IDeliveryMutationContext context, IDeliveryLotRepository lots,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, IPhiComplianceQueries phiComplianceQueries)
    : IRequestHandler<CreateDeliveryLotCommand, Result<CreatedDeliveryLotResponse>>
{
    public async Task<Result<CreatedDeliveryLotResponse>> Handle(CreateDeliveryLotCommand command, CancellationToken ct)
    {
        if (context.LockedContractId is not Guid contractId)
        {
            throw new InvalidOperationException("Delivery creation requires the acquired contract transaction.");
        }
        var loaded = await context.LoadSourceAsync(command.OrchardId, command.SupplyRequestItemId, command.CropSeasonId,
            command.ZoneId, command.HarvestRecordId, command.SupplementaryRequestId, actor.Id, contractId, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(loaded.Error);
        }
        var source = loaded.Value;
        if (source.Contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(OutputContract.NotOpenError(source.Contract.Status));
        }
        if (DeliveryLotQuantityRule.Check(command.DeliveredQuantity!.Value, source.ItemUnitCode) is { } invalidQuantity)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(invalidQuantity);
        }
        // D4: an orchard delivers only under terms it has accepted.
        if (source.AwaitingReconfirmation)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(DeliveryLotErrors.TermsReconfirmationRequired);
        }
        if (source.Season.Variety!.FruitTypeId != source.ContractItem.FruitTypeId ||
            source.ContractItem.VarietyId.HasValue && source.Season.VarietyId != source.ContractItem.VarietyId)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(DeliveryLotErrors.CropSeasonVarietyMismatch);
        }
        if (source.Supplementary is not null && (source.Supplementary.DeliveryDeadline < clock.GetVietnamToday() ||
            source.SupplementaryDelivered + command.DeliveredQuantity!.Value > source.Supplementary.AdditionalQuantity))
        {
            return Result.Failure<CreatedDeliveryLotResponse>(DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuota);
        }
        // Supplementary lots have their own quota; eligibility (allocation > 0) is still enforced by the domain first.
        if (source.Supplementary is null && source.Allocation is { AcceptedQuantity: > 0 })
        {
            var allocationCheck = DeliveryAllocationRule.Check(source.Allocation, source.OrchardDelivered, command.DeliveredQuantity!.Value,
                command.ConfirmAboveAllocation);
            if (allocationCheck.IsFailure)
            {
                return Result.Failure<CreatedDeliveryLotResponse>(allocationCheck.Error);
            }
        }
        var now = clock.GetUtcNow();
        var created = DeliveryLot.Create(command.LotCode, command.OrchardId, command.SupplyRequestItemId, command.CropSeasonId,
            command.ZoneId, command.DeliveryDate!.Value, command.DeliveredQuantity!.Value, now, source.Season, source.Zone,
            source.Contract, source.SupplyItem, source.ContractItem, command.DeliveryInformation, source.Allocation,
            command.SupplementaryRequestId, source.Supplementary, command.HarvestRecordId, source.Harvest,
            deliveryTripReference: command.DeliveryTripReference);
        if (created.IsFailure)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(created.Error);
        }
        var lot = created.Value;
        if (source.Harvest is { } harvest && harvest.HarvestDate > lot.DeliveryDate)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(DeliveryLotErrors.PhiEvidenceInsufficient);
        }

        if (source.Harvest is not null)
        {
            var withinHarvest = DeliveryLot.CheckHarvestRemaining(source.Harvest.TotalHarvestedQuantity, source.ItemUnitCode, lot.DeliveredQuantity,
                source.HarvestUsedKg);
            if (withinHarvest.IsFailure)
            {
                return Result.Failure<CreatedDeliveryLotResponse>(withinHarvest.Error);
            }
        }
        var assessment = await phiComplianceQueries.AssessAsync(
            lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, null, source.Harvest?.HarvestDate, ct);
        if (!assessment.PermitsDelivery)
        {
            return Result.Failure<CreatedDeliveryLotResponse>(DeliveryPhiPolicy.HoldError(assessment));
        }

        await lots.AddAsync(lot, ct);
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Create",
            "LotCode,MemberOrchardId,SupplyRequestItemId,CropSeasonId,ZoneId,DeliveredQuantity,DeliveryInformation,Status",
            null, JsonSerializer.Serialize(new { lot.LotCode, lot.MemberOrchardId, lot.SupplyRequestItemId, lot.CropSeasonId,
                lot.ZoneId, lot.HarvestRecordId, lot.SupplementaryRequestId, lot.DeliveryDate, lot.DeliveredQuantity, lot.DeliveryInformation, lot.DeliveryTripReference, lot.Status }),
            null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await context.StageDeliveryRecipientsAsync(lot.Id, actor.Id, now, ct);
        return Result.Success(new CreatedDeliveryLotResponse(lot.Id, lot.LotCode, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
