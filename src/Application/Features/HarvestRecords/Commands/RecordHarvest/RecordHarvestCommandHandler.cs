using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.HarvestRecords.Common;

namespace HQSCare.Application.Features.HarvestRecords.Commands.RecordHarvest;

internal sealed class RecordHarvestCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    IZoneRepository zoneRepository,
    IMemberOrchardRepository orchardRepository,
    IUnitRepository unitRepository,
    IHarvestGradeRepository gradeRepository,
    IHarvestRecordRepository recordRepository,
    IChangeHistoryRepository historyRepository,
    ICurrentUser currentUser,
    IClientIpProvider clientIpProvider,
    TimeProvider clock,
    IPhiComplianceQueries phiComplianceQueries) : IRequestHandler<RecordHarvestCommand, Result<RecordHarvestResponse>>
{
    public async Task<Result<RecordHarvestResponse>> Handle(
        RecordHarvestCommand request,
        CancellationToken cancellationToken)
    {
        var season = await cropSeasonRepository.GetByIdAsync(request.CropSeasonId, cancellationToken);
        if (season is null)
        {
            return Result.Failure<RecordHarvestResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        // Loading the zone resolves ownership and lets the tracked season expose its Zone to the domain grade checks.
        var zone = await zoneRepository.GetByIdWithoutRowsAsync(season.ZoneId, cancellationToken);
        if (zone is null)
        {
            return Result.Failure<RecordHarvestResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        // Harvest data is private to the orchard owner (GBR-04); a foreign season must look like a missing one.
        var orchard = await orchardRepository.GetByIdAsync(zone.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<RecordHarvestResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<RecordHarvestResponse>(HarvestRecordErrors.SeasonClosed);
        }

        var harvestDate = request.HarvestDate ?? throw new InvalidOperationException("Harvest date must be validated before the handler runs.");
        var unitId = request.MeasurementUnitId ?? throw new InvalidOperationException("Measurement unit must be validated before the handler runs.");
        var enteredQuantity = request.EnteredQuantity ?? throw new InvalidOperationException("Entered quantity must be validated before the handler runs.");

        var unit = await unitRepository.GetByIdAsync(unitId, cancellationToken);
        if (unit is null)
        {
            return Result.Failure<RecordHarvestResponse>(UnitErrors.NotFound(unitId));
        }

        if (unit.Status != MasterDataStatus.Active)
        {
            return Result.Failure<RecordHarvestResponse>(HarvestRecordErrors.MeasurementUnitInactive);
        }

        var lines = request.GradeQuantities ?? [];
        var gradeIds = lines
            .Select(l => (l ?? throw new InvalidOperationException("Grade quantity input must be validated before the handler runs.")).HarvestGradeId
                         ?? throw new InvalidOperationException("Harvest grade ID must be validated before the handler runs."))
            .Distinct()
            .ToList();

        var grades = await gradeRepository.GetByIdsAsync(gradeIds, cancellationToken);
        var gradeLookup = grades.ToDictionary(g => g.Id);

        var breakdowns = new List<(HarvestGrade Grade, decimal Quantity)>(lines.Count);
        foreach (var line in lines)
        {
            var item = line ?? throw new InvalidOperationException("Grade quantity input must be validated before the handler runs.");
            var gradeId = item.HarvestGradeId ?? throw new InvalidOperationException("Harvest grade ID must be validated before the handler runs.");
            var quantityKg = item.QuantityKg ?? throw new InvalidOperationException("Quantity in kg must be validated before the handler runs.");

            if (!gradeLookup.TryGetValue(gradeId, out var grade) || grade.MemberOrchardId != zone.MemberOrchardId)
            {
                return Result.Failure<RecordHarvestResponse>(HarvestGradeErrors.NotFound(gradeId));
            }

            breakdowns.Add((grade, quantityKg));
        }

        var createResult = HarvestRecord.Create(
            season.Id,
            season.ZoneId,
            unit.Id,
            unit.Code,
            harvestDate,
            enteredQuantity,
            season,
            request.EstimatedDiscardedQuantityKg,
            breakdowns);

        if (createResult.IsFailure)
        {
            return Result.Failure<RecordHarvestResponse>(createResult.Error);
        }

        var record = createResult.Value;
        var phiAssessment = await phiComplianceQueries.AssessAsync(
            record.CropSeasonId, record.ZoneId, null, null, record.HarvestDate, cancellationToken);
        // Preserve the existing reporting snapshot for confirmed violations. API reads reassess current evidence.
        record.SetPhiAssessment(phiAssessment.Status == PhiAssessmentStatus.Violation,
            PhiAssessmentPresentation.WarningDetails(phiAssessment));

        cropSeasonRepository.TrackBusinessLink(season);
        await recordRepository.AddAsync(record, cancellationToken);

        var history = ChangeHistory.Create(
            entityType: nameof(HarvestRecord),
            entityId: record.Id,
            action: "Create",
            changedFields: HarvestRecordAuditSnapshot.Fields,
            oldValues: null,
            newValues: JsonSerializer.Serialize(HarvestRecordAuditSnapshot.Of(record)),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: clock.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await historyRepository.AddAsync(history, cancellationToken);

        return Result.Success(new RecordHarvestResponse(record.Id, phiAssessment));
    }
}
