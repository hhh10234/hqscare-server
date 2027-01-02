using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.HarvestRecords.Common;

namespace HQSCare.Application.Features.HarvestRecords.Commands.CorrectHarvestRecord;

internal sealed class CorrectHarvestRecordCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    IZoneRepository zoneRepository,
    IMemberOrchardRepository orchardRepository,
    IHarvestRecordRepository recordRepository,
    IUnitRepository unitRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock,
    IPhiComplianceQueries phiComplianceQueries,
    IHarvestUsageQueries harvestUsage) : IRequestHandler<CorrectHarvestRecordCommand, Result>
{
    public async Task<Result> Handle(
        CorrectHarvestRecordCommand request,
        CancellationToken cancellationToken)
    {
        var season = await cropSeasonRepository.GetByIdAsync(request.CropSeasonId, cancellationToken);
        if (season is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        // Loading the zone resolves ownership and lets the tracked season expose its Zone to the domain checks.
        var zone = await zoneRepository.GetByIdWithoutRowsAsync(season.ZoneId, cancellationToken);
        if (zone is null)
        {
            return Result.Failure(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        // Harvest data is private to the orchard owner (GBR-04); a foreign season must look like a missing one.
        var orchard = await orchardRepository.GetByIdAsync(zone.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        var rowVersion = request.RowVersion ?? throw new InvalidOperationException("Row version must be validated before the handler runs.");

        var record = await recordRepository.GetForCorrectionAsync(request.HarvestRecordId, rowVersion, cancellationToken);
        if (record is null || record.CropSeasonId != season.Id)
        {
            // A harvest record of another season must look like a missing one.
            return Result.Failure(HarvestRecordErrors.NotFound(request.HarvestRecordId));
        }

        if (!record.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }

        var unitId = request.MeasurementUnitId ?? throw new InvalidOperationException("Measurement unit must be validated before the handler runs.");
        var enteredQuantity = request.EnteredQuantity ?? throw new InvalidOperationException("Entered quantity must be validated before the handler runs.");
        var reason = request.CorrectionReason ?? throw new InvalidOperationException("Correction reason must be validated before the handler runs.");

        var unit = await unitRepository.GetByIdAsync(unitId, cancellationToken);
        if (unit is null)
        {
            return Result.Failure(UnitErrors.NotFound(unitId));
        }

        // Retaining the currently assigned unit is permitted even if it is no longer active for new selections.
        if (unit.Id != record.MeasurementUnitId && unit.Status != MasterDataStatus.Active)
        {
            return Result.Failure(HarvestRecordErrors.MeasurementUnitInactive);
        }

        var oldValues = JsonSerializer.Serialize(HarvestRecordAuditSnapshot.Of(record));

        var correctResult = record.Correct(
            unit.Id,
            unit.Code,
            enteredQuantity,
            request.EstimatedDiscardedQuantityKg,
            reason,
            season);

        if (correctResult.IsFailure)
        {
            return Result.Failure(correctResult.Error);
        }

        // GBR-134: the corrected total may not drop below what delivery lots already use; read under the crop season lock.
        if (record.TotalHarvestedQuantity < await harvestUsage.GetUsedKgAsync(record.Id, null, cancellationToken))
        {
            return Result.Failure(HarvestRecordErrors.BelowDeliveredQuantity);
        }

        var phiAssessment = await phiComplianceQueries.AssessAsync(
            record.CropSeasonId, record.ZoneId, record.Id, null, record.HarvestDate, cancellationToken);
        record.SetPhiAssessment(phiAssessment.Status == PhiAssessmentStatus.Violation,
            PhiAssessmentPresentation.WarningDetails(phiAssessment));

        var snapshot = correctResult.Value;
        recordRepository.TrackCorrection(record);

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestRecord),
            entityId: record.Id,
            action: "Update",
            changedFields: HarvestRecordAuditSnapshot.Fields,
            oldValues: oldValues,
            newValues: JsonSerializer.Serialize(HarvestRecordAuditSnapshot.Of(record)),
            reason: snapshot.CorrectionReason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success();
    }
}
