using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PhiComplianceQueries(ApplicationDbContext dbContext) : IPhiComplianceQueries
{
    public async Task<PhiAssessmentResponse> AssessAsync(
        Guid cropSeasonId, Guid zoneId, Guid? harvestRecordId, Guid? deliveryLotId, DateOnly? harvestDate, CancellationToken ct)
    {
        var target = new PhiAssessmentTarget(cropSeasonId, zoneId, harvestRecordId, deliveryLotId, harvestDate);
        var results = await AssessBatchAsync([target], ct);
        return results[target];
    }

    public async Task<IReadOnlyDictionary<PhiAssessmentTarget, PhiAssessmentResponse>> AssessBatchAsync(
        IReadOnlyCollection<PhiAssessmentTarget> targets, CancellationToken ct)
    {
        var result = new Dictionary<PhiAssessmentTarget, PhiAssessmentResponse>(targets.Count);
        if (targets.Count == 0)
        {
            return result;
        }

        var seasonIds = targets.Select(target => target.CropSeasonId).Distinct().ToArray();
        var zoneIds = targets.Select(target => target.ZoneId).Distinct().ToArray();
        var harvestIds = targets.Where(target => target.HarvestRecordId.HasValue)
            .Select(target => target.HarvestRecordId!.Value).Distinct().ToArray();
        var lotIds = targets.Where(target => target.DeliveryLotId.HasValue)
            .Select(target => target.DeliveryLotId!.Value).Distinct().ToArray();

        var scopes = await dbContext.CropSeasons.AsNoTracking()
            .Where(season => seasonIds.Contains(season.Id) && season.Zone != null)
            .Select(season => new AssessmentScope(season.Id, season.ZoneId, season.VarietyId, season.Zone!.MemberOrchardId, season.StartDate))
            .ToDictionaryAsync(scope => scope.SeasonId, ct);
        var harvests = await dbContext.HarvestRecords.AsNoTracking().Where(record => harvestIds.Contains(record.Id))
            .Select(record => new HarvestSource(record.Id, record.CropSeasonId, record.ZoneId, record.HarvestDate))
            .ToDictionaryAsync(record => record.Id, ct);
        var lots = await dbContext.DeliveryLots.AsNoTracking().Where(lot => lotIds.Contains(lot.Id))
            .Select(lot => new LotSource(lot.Id, lot.CropSeasonId, lot.ZoneId, lot.MemberOrchardId, lot.HarvestRecordId, lot.DeliveryDate))
            .ToDictionaryAsync(lot => lot.Id, ct);
        foreach (var zoneId in scopes.Values.Select(scope => scope.ZoneId).Distinct().Order())
        {
            await PhiEvidenceRegionLock.AcquireIfInTransactionAsync(dbContext, zoneId, ct);
        }

        var heldSeasons = await dbContext.Set<DeliveryHold>().AsNoTracking()
            .Where(h => seasonIds.Contains(h.CropSeasonId) && h.ReleasedAt == null)
            .Select(h => h.CropSeasonId).Distinct().ToHashSetAsync(ct);
        heldSeasons.UnionWith(await SeasonOperations.HeldAsync(dbContext, seasonIds, ct));
        var heldLots = await SeasonOperations.HeldLotsAsync(dbContext, lotIds, ct);
        var evidence = await LoadEvidenceAsync(zoneIds, ct);

        var orchardIds = scopes.Values.Select(scope => scope.OrchardId).Distinct().ToArray();
        var resources = await ReadLegacyResourcesAsync(orchardIds, ct);
        var resourcesByOrchard = resources.ToLookup(resource => resource.OrchardId);
        var evidenceByZone = evidence.ToLookup(row => row.ZoneId);

        foreach (var target in targets.Distinct())
        {
            scopes.TryGetValue(target.CropSeasonId, out var scope);
            if (scope is null || scope.ZoneId != target.ZoneId)
            {
                result.Add(target, Evaluate(null, null, [], [], []));
                continue;
            }

            var rows = evidenceByZone[target.ZoneId].ToList();
            var issues = new HashSet<PhiReasonCode>();
            var harvest = ResolveHarvestDate(target, scope, harvests, lots, rows, issues);
            if (harvest is null)
            {
                result.Add(target, Evaluate(scope.StartDate, null, [], [], issues));
                continue;
            }

            var applications = SelectApplications(rows, resourcesByOrchard[scope.OrchardId], target.ZoneId, harvest.Value, issues);
            var coverage = rows.Where(row => row.SeasonId == target.CropSeasonId && row.VarietyId == scope.VarietyId && row.IsVerifiedCurrent
                    && row.Kind is PhiEvidenceKind.Coverage or PhiEvidenceKind.NonUse && row.EndDate.HasValue)
                .Select(row => new PhiCoverageInterval(row.Date, row.EndDate!.Value, row.Kind == PhiEvidenceKind.NonUse))
                .ToArray();
            result.Add(target, Evaluate(scope.StartDate, harvest, applications, coverage, issues));
        }

        foreach (var target in targets.Distinct().Where(t => heldSeasons.Contains(t.CropSeasonId) ||
            (t.DeliveryLotId is Guid lot && heldLots.Contains(lot))))
        {
            result[target] = result[target] with
            {
                HasActiveSafetyHold = true,
                PermitsDelivery = false,
                PermitsAcceptance = false
            };
        }

        return result;
    }

    public async Task<DateOnly?> GetVerifiedEarliestHarvestDateAsync(Guid cropSeasonId, Guid zoneId, CancellationToken ct)
    {
        await PhiEvidenceRegionLock.AcquireIfInTransactionAsync(dbContext, zoneId, ct);
        return await EvidenceRows()
            .Where(row => row.SeasonId == cropSeasonId && row.ZoneId == zoneId
                && row.Kind == PhiEvidenceKind.PlannedHarvest && row.Version == row.CurrentVersion
                && row.CurrentStatus == PhiEvidenceStatus.Verified && row.Status == PhiEvidenceStatus.Verified)
            .MinAsync(row => (DateOnly?)row.Date, ct);
    }

    public async Task<IReadOnlyList<PhiVerifiedLabelBasisResponse>> GetVerifiedLabelBasisAsync(
        Guid cropSeasonId, Guid zoneId, Guid inputProductId, DateOnly useDate, CancellationToken ct)
    {
        await PhiEvidenceRegionLock.AcquireIfInTransactionAsync(dbContext, zoneId, ct);
        var rows = await EvidenceRows().Where(row => row.SeasonId == cropSeasonId && row.ZoneId == zoneId
            && row.ProductId == inputProductId && row.Kind == PhiEvidenceKind.LabelBasis
            && row.Version == row.CurrentVersion && row.Status == PhiEvidenceStatus.Verified
            && row.Date <= useDate && (row.EndDate == null || row.EndDate >= useDate)).ToListAsync(ct);
        return rows.Select(ToLabel).OfType<PhiVerifiedLabelBasisResponse>().ToArray();
    }

    public async Task<IReadOnlyList<PhiScheduleApplicationContext>> GetVerifiedScheduleApplicationContextsAsync(
        Guid cropSeasonId, Guid zoneId, Guid varietyId, Guid careActionId, Guid inputProductId, decimal plannedQuantity,
        CancellationToken ct)
    {
        await PhiEvidenceRegionLock.AcquireIfInTransactionAsync(dbContext, zoneId, ct);
        // The action defaults are inventory quantities. A verified application linked to that action
        // must use the same stocked product and a dose expressed in that stock unit.
        var applications = await (
            from row in EvidenceRows()
            where row.SeasonId == cropSeasonId && row.ZoneId == zoneId && row.VarietyId == varietyId
                && row.Kind == PhiEvidenceKind.Application && row.ProductId == inputProductId
                && row.Version == row.CurrentVersion && row.CurrentStatus == PhiEvidenceStatus.Verified
                && row.Status == PhiEvidenceStatus.Verified
            join resource in dbContext.TaskResources.AsNoTracking() on row.ResourceId equals (Guid?)resource.Id
            join careTask in dbContext.CareTasks.AsNoTracking() on resource.CareTaskId equals careTask.Id
            join expectedCare in dbContext.ExpectedCares.AsNoTracking() on careTask.ExpectedCareId equals (Guid?)expectedCare.Id
            join inventoryItem in dbContext.InventoryItems.AsNoTracking() on resource.InventoryItemId equals inventoryItem.Id
            join stockUnit in dbContext.Units.AsNoTracking() on inventoryItem.StockUnitId equals stockUnit.Id
            where careTask.CropSeasonId == cropSeasonId && careTask.Status == CareTaskStatus.Verified
                && expectedCare.CareActionId == careActionId
                && resource.PlannedQuantity == plannedQuantity
                && inventoryItem.ItemType == InventoryItemType.ConsumableMaterial
                && inventoryItem.Status == InventoryItemStatus.Active
                && inventoryItem.MemberOrchardId == careTask.MemberOrchardId
                && inventoryItem.InputProductId == inputProductId
            select new { row.Use, row.Method, row.Dose, row.DoseUnit, resource.ActualQuantityUsed, StockUnit = stockUnit.Code })
            .ToListAsync(ct);

        if (applications.Any(application =>
            string.IsNullOrWhiteSpace(application.Use) || string.IsNullOrWhiteSpace(application.Method)
            || application.Dose is null or <= 0 || application.Dose != application.ActualQuantityUsed
            || !string.Equals(application.DoseUnit, application.StockUnit, StringComparison.OrdinalIgnoreCase)))
        {
            return [];
        }

        return applications
            .Select(application => new PhiScheduleApplicationContext(
                application.Use!.ToUpperInvariant(), application.Method!.ToUpperInvariant(), application.StockUnit))
            .Distinct().ToArray();
    }

    private async Task<List<PhiTaskResourceProjection>> ReadLegacyResourcesAsync(Guid[] orchardIds, CancellationToken ct)
    {
        if (orchardIds.Length == 0)
        {
            return [];
        }

        if (dbContext.Database.IsSqlServer() && dbContext.Database.CurrentTransaction is not null)
        {
            // Read execution columns so a covering index on IDs alone cannot satisfy the locking read.
            foreach (var orchardId in orchardIds.Order())
            {
                await dbContext.Database.ExecuteSqlInterpolatedAsync($"""
                    SELECT task.Status, task.CompletedAt, resource.ActualQuantityUsed
                    FROM dbo.CareTasks task WITH (HOLDLOCK)
                    LEFT JOIN dbo.TaskResources resource WITH (HOLDLOCK) ON resource.CareTaskId = task.Id
                    WHERE task.MemberOrchardId = {orchardId}
                    """, ct);
            }
        }

        // Collect execution facts first so the target-plant links do not multiply the resource rows in SQL.
        var resources = await (
            from resource in dbContext.TaskResources
            join task in dbContext.CareTasks on resource.CareTaskId equals task.Id
            join item in dbContext.InventoryItems on resource.InventoryItemId equals item.Id
            where orchardIds.Contains(task.MemberOrchardId)
                && item.ItemType == InventoryItemType.ConsumableMaterial
                && (resource.ActualQuantityUsed > 0 || (resource.ActualQuantityUsed == null
                    && (task.Status == CareTaskStatus.Completed || task.Status == CareTaskStatus.Verified
                        || task.CompletedAt != null || task.TargetPlants.Any(target => target.TreatedAt != null))))
            select new
            {
                resource.Id,
                resource.CareTaskId,
                task.MemberOrchardId,
                item.InputProductId,
                CatalogCategory = item.InputProduct == null ? null : item.InputProduct.Category,
                CatalogRegistration = item.InputProduct == null ? null : item.InputProduct.RegistrationCode,
                CatalogHasRestrictions = item.InputProduct != null
                    && (item.InputProduct.PreHarvestIntervalDays != 0 || item.InputProduct.ReEntryIntervalHours != 0)
            }).IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);

        if (resources.Count == 0)
        {
            return [];
        }

        var taskIds = resources.Select(resource => resource.CareTaskId).Distinct().ToArray();
        var taskScopes = await dbContext.CareTasks.IgnoreQueryFilters().AsNoTracking()
            .Where(task => EF.Parameter(taskIds).Contains(task.Id))
            .Select(task => new
            {
                task.Id,
                SeasonZoneId = task.CropSeason == null ? (Guid?)null : task.CropSeason.ZoneId,
                task.TargetZoneId,
                TargetRowZoneId = task.TargetRow == null ? (Guid?)null : task.TargetRow.ZoneId,
                TargetPlantZoneId = task.TargetPlant == null || task.TargetPlant.PlantPosition == null
                    || task.TargetPlant.PlantPosition.PlantingRow == null ? (Guid?)null : task.TargetPlant.PlantPosition.PlantingRow.ZoneId
            }).ToListAsync(ct);
        var plantZones = await dbContext.CareTaskPlants.IgnoreQueryFilters().AsNoTracking()
            .Where(target => EF.Parameter(taskIds).Contains(target.CareTaskId)
                && target.Plant != null && target.Plant.PlantPosition != null && target.Plant.PlantPosition.PlantingRow != null)
            .Select(target => new { target.CareTaskId, target.Plant!.PlantPosition!.PlantingRow!.ZoneId })
            .ToListAsync(ct);
        var plantZonesByTask = plantZones.GroupBy(target => target.CareTaskId)
            .ToDictionary(group => group.Key, group => group.Select(target => target.ZoneId).ToArray());

        return (from resource in resources
                join scope in taskScopes on resource.CareTaskId equals scope.Id
                select new PhiTaskResourceProjection(resource.Id, resource.CareTaskId, resource.MemberOrchardId,
                    scope.SeasonZoneId, resource.InputProductId, true, scope.TargetZoneId, scope.TargetRowZoneId,
                    scope.TargetPlantZoneId, plantZonesByTask.GetValueOrDefault(resource.CareTaskId) ?? [],
                    resource.CatalogCategory, resource.CatalogRegistration, resource.CatalogHasRestrictions)).ToList();
    }

    private Task<List<EvidenceRow>> LoadEvidenceAsync(Guid[] zoneIds, CancellationToken ct) =>
        EvidenceRows().Where(row => zoneIds.Contains(row.ZoneId)
            && (row.Version == row.CurrentVersion
                || ((row.Kind == PhiEvidenceKind.Application || row.Kind == PhiEvidenceKind.LabelBasis) && row.Status == PhiEvidenceStatus.Verified)))
            .ToListAsync(ct);

    private IQueryable<EvidenceRow> EvidenceRows() =>
        dbContext.PhiEvidenceRevisions.AsNoTracking().Where(revision => revision.Document != null)
            .Select(revision => new EvidenceRow
            {
                DocumentId = revision.DocumentId,
                RevisionId = revision.Id,
                SeasonId = revision.Document!.CropSeasonId,
                ZoneId = revision.Document.ZoneId,
                VarietyId = revision.Document.VarietyId,
                Kind = revision.Document.Kind,
                ProductId = revision.Document.InputProductId,
                ResourceId = revision.Document.TaskResourceId,
                LotId = revision.Document.DeliveryLotId,
                CurrentVersion = revision.Document.CurrentVersion,
                CurrentStatus = revision.Document.CurrentStatus,
                Version = revision.Version,
                Date = revision.Date,
                EndDate = revision.EndDate,
                SourceReference = revision.SourceReference,
                Status = revision.Status,
                LabelRevisionId = revision.LabelEvidenceRevisionId,
                RegistrationCode = revision.RegistrationCode,
                RegistrationVersion = revision.RegistrationVersion,
                Use = revision.ApplicationUse,
                Method = revision.ApplicationMethod,
                Dose = revision.Dose,
                MinimumDose = revision.MinimumDose,
                MaximumDose = revision.MaximumDose,
                DoseUnit = revision.DoseUnit,
                PhiDays = revision.PreHarvestIntervalDays,
                ReiHours = revision.ReEntryIntervalHours
            });

    private static DateOnly? ResolveHarvestDate(
        PhiAssessmentTarget target,
        AssessmentScope scope,
        IReadOnlyDictionary<Guid, HarvestSource> harvests,
        IReadOnlyDictionary<Guid, LotSource> lots,
        IReadOnlyList<EvidenceRow> rows,
        HashSet<PhiReasonCode> issues)
    {
        if (target.DeliveryLotId is { } lotId)
        {
            if (!lots.TryGetValue(lotId, out var lot) || lot.SeasonId != scope.SeasonId || lot.ZoneId != scope.ZoneId
                || lot.OrchardId != scope.OrchardId || lot.HarvestRecordId != target.HarvestRecordId)
            {
                return null;
            }

            var deliveryDate = target.ProposedDeliveryDate ?? lot.DeliveryDate;
            if (lot.HarvestRecordId is { } attachedId)
            {
                return harvests.TryGetValue(attachedId, out var attached) && attached.IsInScope(scope)
                    && attached.Date <= deliveryDate
                    ? attached.Date
                    : null;
            }

            var substitutes = rows.Where(row => row.SeasonId == scope.SeasonId && row.VarietyId == scope.VarietyId
                    && row.Kind == PhiEvidenceKind.HarvestSubstitute && row.LotId == lot.Id
                    && (row.CurrentStatus != PhiEvidenceStatus.Rejected || row.Status != PhiEvidenceStatus.Rejected))
                .ToArray();
            var verifiedDates = substitutes.Where(row => row.IsVerifiedCurrent)
                .Select(row => row.Date).Distinct().ToArray();
            if (verifiedDates.Length > 1)
            {
                issues.Add(PhiReasonCode.ConflictingHarvestEvidence);
                return null;
            }

            return verifiedDates is [var date] && date >= scope.StartDate && date <= deliveryDate
                && substitutes.All(row => row.IsVerifiedCurrent) ? date : null;
        }

        if (target.HarvestRecordId is { } recordId)
        {
            return harvests.TryGetValue(recordId, out var standalone) && standalone.IsInScope(scope)
                ? target.HarvestDate ?? standalone.Date
                : null;
        }

        return target.HarvestDate;
    }

    private static PhiApplicationResponse[] SelectApplications(
        IReadOnlyList<EvidenceRow> rows,
        IEnumerable<PhiTaskResourceProjection> resources,
        Guid zoneId,
        DateOnly harvest,
        HashSet<PhiReasonCode> issues)
    {
        var appliedDocuments = rows.Where(row => row.Kind == PhiEvidenceKind.Application).ToLookup(row => row.DocumentId);
        var assertedResourceIds = appliedDocuments.SelectMany(group => group).Select(row => row.ResourceId).ToHashSet();
        var verifiedResourceIds = appliedDocuments.SelectMany(group => group).Where(row => row.IsVerifiedCurrent)
            .Select(row => row.ResourceId).ToHashSet();
        var nonPesticideResourceIds = rows.Where(row => row.Kind == PhiEvidenceKind.NonPesticideMaterial && row.IsVerifiedCurrent)
            .Select(row => (row.ResourceId, row.ProductId)).ToHashSet();
        var byResource = resources.Where(resource => resource.Affects(zoneId)
                || (resource.IsRegionUnspecified && resource.SeasonZoneId is null))
            .ToDictionary(resource => resource.ResourceId);
        var labels = rows.Where(row => row.Kind == PhiEvidenceKind.LabelBasis && row.Status == PhiEvidenceStatus.Verified)
            .Select(row => new { row.SeasonId, row.IsVerifiedCurrent, Basis = ToLabel(row) })
            .Where(label => label.Basis is not null)
            .Select(label => new LabelSnapshot(label.SeasonId, label.IsVerifiedCurrent, label.Basis!))
            .ToArray();
        var applications = new List<PhiApplicationResponse>();

        foreach (var document in appliedDocuments)
        {
            var current = document.Single(row => row.Version == row.CurrentVersion);
            var previousVerified = document.Where(row => row.Status == PhiEvidenceStatus.Verified && row.Version < current.Version)
                .MaxBy(row => row.Version);
            var applicable = current.IsVerifiedCurrent ? current : previousVerified;
            if (!current.IsVerifiedCurrent && (current.Date <= harvest || previousVerified?.Date <= harvest))
            {
                issues.Add(PhiReasonCode.UnverifiedApplicationEvidence);
            }

            if (applicable is not { } application)
            {
                if (current.Date <= harvest)
                {
                    applications.Add(ToApplication(current, null, byResource, verified: false));
                }

                continue;
            }

            if (application.Date <= harvest)
            {
                var label = FindLabel(application, labels, issues);
                applications.Add(ToApplication(application, label, byResource, verified: true));
            }
        }

        foreach (var resource in byResource.Values)
        {
            if (verifiedResourceIds.Contains(resource.ResourceId) ||
                (!resource.HasCatalogPesticideSignal && !assertedResourceIds.Contains(resource.ResourceId)
                    && nonPesticideResourceIds.Contains((resource.ResourceId, resource.ProductId))))
            {
                continue;
            }

            applications.Add(new PhiApplicationResponse(null, null, resource.TaskId, resource.ResourceId, resource.ProductId, null, null, null, null, null, null));
            issues.Add(PhiReasonCode.MissingLabelBasis);
        }

        return applications.OrderBy(application => application.ActualApplicationDate)
            .ThenBy(application => application.EvidenceId).ThenBy(application => application.CareTaskId).ToArray();
    }

    private static PhiVerifiedLabelBasisResponse? FindLabel(
        EvidenceRow application,
        IReadOnlyList<LabelSnapshot> labels,
        HashSet<PhiReasonCode> issues)
    {
        var candidates = labels.Where(label => label.SeasonId == application.SeasonId
            && (label.IsCurrent || label.Basis.RevisionId == application.LabelRevisionId)
            && IsApplicable(label.Basis, application))
            .Select(label => label.Basis)
            .ToArray();
        var pinned = candidates.SingleOrDefault(label => label.RevisionId == application.LabelRevisionId);
        var conflicting = candidates.Select(label => (label.RegistrationCode, label.RegistrationVersion,
            label.PreHarvestIntervalDays, label.ReEntryIntervalHours)).Distinct().Skip(1).Any();
        var amendedSameEdition = pinned is not null && labels.Any(label => label.IsCurrent
            && label.Basis.EvidenceId == pinned.EvidenceId && label.Basis.RevisionId != pinned.RevisionId
            && string.Equals(label.Basis.RegistrationCode, pinned.RegistrationCode, StringComparison.OrdinalIgnoreCase)
            && string.Equals(label.Basis.RegistrationVersion, pinned.RegistrationVersion, StringComparison.OrdinalIgnoreCase)
            && !IsApplicable(label.Basis, application));
        if (conflicting || amendedSameEdition)
        {
            issues.Add(PhiReasonCode.ConflictingLabelBasis);
        }

        return pinned;
    }

    private static bool IsApplicable(PhiVerifiedLabelBasisResponse label, EvidenceRow application) =>
        label.InputProductId == application.ProductId && label.VarietyId == application.VarietyId
        && label.EffectiveFrom <= application.Date && (label.EffectiveThrough is null || label.EffectiveThrough >= application.Date)
        && MatchesUse(label, application);

    private static bool MatchesUse(PhiVerifiedLabelBasisResponse label, EvidenceRow application) =>
        application.Dose is { } dose && dose >= label.MinimumDose && dose <= label.MaximumDose
        && string.Equals(label.ApplicationUse, application.Use, StringComparison.OrdinalIgnoreCase)
        && string.Equals(label.ApplicationMethod, application.Method, StringComparison.OrdinalIgnoreCase)
        && string.Equals(label.DoseUnit, application.DoseUnit, StringComparison.OrdinalIgnoreCase);

    private static PhiVerifiedLabelBasisResponse? ToLabel(EvidenceRow row) =>
        row is { ProductId: { } productId, MinimumDose: { } minimumDose, MaximumDose: { } maximumDose, PhiDays: { } days }
        && !string.IsNullOrWhiteSpace(row.RegistrationCode) && !string.IsNullOrWhiteSpace(row.RegistrationVersion)
        && !string.IsNullOrWhiteSpace(row.SourceReference) && !string.IsNullOrWhiteSpace(row.Use)
        && !string.IsNullOrWhiteSpace(row.Method) && !string.IsNullOrWhiteSpace(row.DoseUnit)
        ? new PhiVerifiedLabelBasisResponse(row.DocumentId, row.RevisionId, row.Version, productId, row.VarietyId,
            row.RegistrationCode, row.RegistrationVersion, row.SourceReference, row.Use, row.Method, minimumDose, maximumDose, row.DoseUnit,
            row.Date, row.EndDate, days, row.ReiHours)
        : null;

    private static PhiApplicationResponse ToApplication(
        EvidenceRow row, PhiVerifiedLabelBasisResponse? basis, Dictionary<Guid, PhiTaskResourceProjection> resources, bool verified)
    {
        var sourceId = row.ResourceId is { } resourceId && resources.TryGetValue(resourceId, out var source) ? source.TaskId : (Guid?)null;
        var date = verified ? row.Date : (DateOnly?)null;
        var interval = new PhiApplicationInterval(date, basis?.PreHarvestIntervalDays);
        return new PhiApplicationResponse(row.DocumentId, row.Version, sourceId, row.ResourceId, row.ProductId, verified ? row.SourceReference : null, date, interval.PreHarvestIntervalDays,
            basis?.ReEntryIntervalHours, interval.SafeFrom, basis);
    }

    private static PhiAssessmentResponse Evaluate(
        DateOnly? start,
        DateOnly? harvest,
        IReadOnlyList<PhiApplicationResponse> applications,
        IReadOnlyList<PhiCoverageInterval> coverage,
        IReadOnlyCollection<PhiReasonCode> issues)
    {
        var intervals = applications.Select(row => new PhiApplicationInterval(row.ActualApplicationDate, row.PreHarvestIntervalDays)).ToArray();
        var result = PhiEvidenceAssessment.Evaluate(start, harvest, intervals, coverage, issues);
        var permits = result.Status == PhiAssessmentStatus.Compliant;
        return new PhiAssessmentResponse(result.Status, result.ReasonCodes, harvest, result.EarliestSafeHarvestDate, applications, permits, permits);
    }

    private sealed record AssessmentScope(Guid SeasonId, Guid ZoneId, Guid VarietyId, Guid OrchardId, DateOnly StartDate);

    private sealed record HarvestSource(Guid Id, Guid SeasonId, Guid ZoneId, DateOnly Date)
    {
        public bool IsInScope(AssessmentScope scope) => SeasonId == scope.SeasonId && ZoneId == scope.ZoneId && Date >= scope.StartDate;
    }

    private sealed record LotSource(Guid Id, Guid SeasonId, Guid ZoneId, Guid OrchardId, Guid? HarvestRecordId, DateOnly DeliveryDate);

    private sealed record LabelSnapshot(Guid SeasonId, bool IsCurrent, PhiVerifiedLabelBasisResponse Basis);

    private sealed record EvidenceRow
    {
        public Guid DocumentId { get; init; }
        public Guid RevisionId { get; init; }
        public Guid SeasonId { get; init; }
        public Guid ZoneId { get; init; }
        public Guid VarietyId { get; init; }
        public PhiEvidenceKind Kind { get; init; }
        public Guid? ProductId { get; init; }
        public Guid? ResourceId { get; init; }
        public Guid? LotId { get; init; }
        public int CurrentVersion { get; init; }
        public PhiEvidenceStatus CurrentStatus { get; init; }
        public int Version { get; init; }
        public DateOnly Date { get; init; }
        public DateOnly? EndDate { get; init; }
        public string SourceReference { get; init; } = string.Empty;
        public PhiEvidenceStatus Status { get; init; }
        public Guid? LabelRevisionId { get; init; }
        public string? RegistrationCode { get; init; }
        public string? RegistrationVersion { get; init; }
        public string? Use { get; init; }
        public string? Method { get; init; }
        public decimal? Dose { get; init; }
        public decimal? MinimumDose { get; init; }
        public decimal? MaximumDose { get; init; }
        public string? DoseUnit { get; init; }
        public int? PhiDays { get; init; }
        public int? ReiHours { get; init; }
        public bool IsVerifiedCurrent => Version == CurrentVersion && CurrentStatus == PhiEvidenceStatus.Verified && Status == PhiEvidenceStatus.Verified;
    }
}
