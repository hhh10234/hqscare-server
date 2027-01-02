using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Application.Features.DeliveryLots.Validation;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.ValueObjects;
using MediatR;
using HQSCare.Application.Features.DeliveryLots.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;

internal sealed class UpdateDeliveryLotCommandHandler(IDeliveryMutationContext context, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock, IPhiComplianceQueries phiComplianceQueries)
    : IRequestHandler<UpdateDeliveryLotCommand, Result<DeliveryLotMutationResponse>>
{
    public async Task<Result<DeliveryLotMutationResponse>> Handle(UpdateDeliveryLotCommand command, CancellationToken ct)
    {
        var loaded = await context.LoadLotAsync(command.DeliveryLotId, actor.Id, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(loaded.Error);
        }
        var source = loaded.Value;
        var lot = source.Lot;
        if (source.Contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<DeliveryLotMutationResponse>(OutputContract.NotOpenError(source.Contract.Status));
        }
        if (!lot.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<DeliveryLotMutationResponse>(CommonErrors.ConcurrencyConflict);
        }
        if (lot.Status != DeliveryLotStatus.Delivered)
        {
            return Result.Failure<DeliveryLotMutationResponse>(DeliveryLotErrors.NotEditable);
        }
        var quantity = command.DeliveredQuantity!.Value;
        if (quantity != lot.DeliveredQuantity && DeliveryLotQuantityRule.Check(quantity, source.ItemUnitCode) is { } invalidQuantity)
        {
            return Result.Failure<DeliveryLotMutationResponse>(invalidQuantity);
        }
        var increases = quantity > lot.DeliveredQuantity;
        // F5: while the commitment awaits reconfirmation only a raise is blocked; lowering, re-dating and cancelling stay open.
        if (increases && source.AwaitingReconfirmation)
        {
            return Result.Failure<DeliveryLotMutationResponse>(DeliveryLotErrors.TermsReconfirmationRequired);
        }
        if (source.Supplementary is not null)
        {
            if (source.SupplementaryDeliveredByOthers + quantity > source.Supplementary.AdditionalQuantity
                || increases && source.Supplementary.DeliveryDeadline < clock.GetVietnamToday())
            {
                return Result.Failure<DeliveryLotMutationResponse>(DeliveryLotErrors.DeliveredQuantityExceedsSupplementaryQuota);
            }
        }
        else
        {
            var allocationCheck = DeliveryAllocationRule.Check(source.Allocation, source.OrchardDeliveredByOthers, quantity, command.ConfirmAboveAllocation);
            if (allocationCheck.IsFailure)
            {
                return Result.Failure<DeliveryLotMutationResponse>(allocationCheck.Error);
            }
        }
        // GBR-133: a raised lot must still fit its harvest; lots of items not measured by mass (pre-v0.6) are not checked.
        if (increases && source.HarvestTotalKg is { } harvestTotal && HarvestMassUnit.GetConversionFactor(source.ItemUnitCode) is not null)
        {
            var withinHarvest = DeliveryLot.CheckHarvestRemaining(harvestTotal, source.ItemUnitCode, quantity, source.HarvestUsedKgByOthers);
            if (withinHarvest.IsFailure)
            {
                return Result.Failure<DeliveryLotMutationResponse>(withinHarvest.Error);
            }
        }

        var deliveryDate = command.DeliveryDate!.Value;
        if (increases || deliveryDate != lot.DeliveryDate)
        {
            var target = new PhiAssessmentTarget(lot.CropSeasonId, lot.ZoneId, lot.HarvestRecordId, lot.Id, null)
            {
                ProposedDeliveryDate = deliveryDate
            };
            var assessments = await phiComplianceQueries.AssessBatchAsync([target], ct);
            var assessment = assessments[target];
            if (assessment.HarvestDate is null)
            {
                return Result.Failure<DeliveryLotMutationResponse>(DeliveryLotErrors.PhiEvidenceInsufficient);
            }

            if (increases && !assessment.PermitsDelivery)
            {
                return Result.Failure<DeliveryLotMutationResponse>(DeliveryPhiPolicy.HoldError(assessment));
            }
        }

        var before = new { lot.DeliveredQuantity, lot.DeliveryDate, lot.DeliveryInformation, lot.DeliveryTripReference };
        var updated = lot.Update(quantity, deliveryDate, command.DeliveryInformation, command.DeliveryTripReference);
        if (updated.IsFailure)
        {
            return Result.Failure<DeliveryLotMutationResponse>(updated.Error);
        }
        var now = clock.GetUtcNow();
        var reason = command.Reason!.Trim();
        await histories.AddAsync(ChangeHistory.Create("DeliveryLot", lot.Id, "Update", string.Join(',', updated.Value),
            JsonSerializer.Serialize(before),
            JsonSerializer.Serialize(new { lot.DeliveredQuantity, lot.DeliveryDate, lot.DeliveryInformation, lot.DeliveryTripReference }),
            reason, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await context.StageDeliveryChangedRecipientsAsync(lot.Id, actor.Id, now, DeliveryLotChangeMessage.Updated(lot, updated.Value, reason), ct);
        return Result.Success(new DeliveryLotMutationResponse(lot.Id, lot.Status, lot.DeliveredQuantity, () => lot.RowVersion));
    }
}
