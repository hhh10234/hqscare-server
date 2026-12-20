using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU4CareTaskAndDomainLifecycleParityGapTests
{
    private static readonly DateOnly _today = new(2026, 4, 16);
    private static readonly DateTimeOffset _now = new(2026, 4, 16, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private static LineString CreateLineString(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);

    private static Point CreatePoint(double x, double y) =>
        _geometryFactory.CreatePoint(new Coordinate(x, y));

    private static void LinkRowToZone(PlantingRow row, Zone zone) =>
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, zone);

    private static void LinkPositionToRow(PlantPosition position, PlantingRow row) =>
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow))!.SetValue(position, row);

    private static void LinkPlantToPosition(Plant plant, PlantPosition position) =>
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition))!.SetValue(plant, position);

    private static (Zone zone, PlantingRow row, PlantPosition position, Plant plant) CreateSpatialHierarchy(
        Guid orchardId,
        DateOnly plantingDate,
        DateOnly today,
        string zoneCode = "Z01",
        string rowCode = "R01")
    {
        var zone = Zone.Create(orchardId, $"Zone {zoneCode}", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var row = PlantingRow.Create(zone.Id, $"Row {rowCode}", CreateLineString(106.01, 10.01, 106.02, 10.02));
        LinkRowToZone(row, zone);
        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.015, 10.015));
        LinkPositionToRow(position, row);
        var plantResult = Plant.Create(position.Id, Guid.NewGuid(), plantingDate, today);
        Assert.That(plantResult.IsSuccess, Is.True);
        var plant = plantResult.Value;
        LinkPlantToPosition(plant, position);
        return (zone, row, position, plant);
    }

    private static (
        VarietyLifecycle baseline,
        LifecycleStage lStage,
        SeasonalStage sStage1,
        SeasonalStage sStage2,
        CareAction recAction,
        CareAction oneTimeAction) CreateTwoStageBaseline(Guid orchardId, Guid varietyId, DateOnly baselineDate)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, baselineDate, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage1 = lStage.AddSeasonalStage(10, "Ra hoa").Value;
        var recAction = sStage1.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null).Value;
        var oneTimeAction = sStage1.AddCareAction("Tỉa cành", CareActionRecurrence.OneTime, null, "Sau thu hoạch").Value;
        var sStage2 = lStage.AddSeasonalStage(20, "Đậu trái").Value;
        var stage2RecResult = sStage2.AddCareAction("Bón NPK", CareActionRecurrence.Recurring, 14, null);
        Assert.That(stage2RecResult.IsSuccess, Is.True);
        return (baseline, lStage, sStage1, sStage2, recAction, oneTimeAction);
    }

    private static (Guid orchardId, Zone zone, CropSeason season, CropSeasonStage stage) CreateRoutineContext(
        DateOnly? startDate = null,
        DateOnly? endDate = null)
    {
        var baseDate = startDate ?? _today;
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, _) = CreateTwoStageBaseline(orchardId, varietyId, baseDate);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ 2026",
            baseDate,
            endDate: endDate,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;
        var stageResult = season.AddStage(sStage1.Id, 10, "Giai đoạn 1", baseDate.AddDays(30));
        Assert.That(stageResult.IsSuccess, Is.True);
        var activateResult = season.ActivateInitialStage(sStage1.Id, baseDate);
        Assert.That(activateResult.IsSuccess, Is.True);
        return (orchardId, zone, season, stageResult.Value);
    }

    private static CareTask CreateRoutineTask(
        Guid orchardId,
        Zone zone,
        CropSeason season,
        CropSeasonStage stage,
        DateOnly? executionDate = null,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        string? notes = null,
        int? cycleIntervalDays = null)
    {
        var result = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: executionDate ?? _today.AddDays(1),
            executionMethod: executionMethod,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: notes,
            cycleIntervalDays: cycleIntervalDays);
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    [Test]
    public void UT_CTK_012_CreateRoutine_WhenMissingCropSeasonStageId_ShouldReturnCropSeasonRequired_AndAllowPastDate()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();

        var missingStageResult = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: null,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(missingStageResult.IsFailure, Is.True);
        Assert.That(missingStageResult.Error, Is.EqualTo(CareTaskErrors.CropSeasonRequired));

        var pastDate = _today.AddDays(-5);
        var pastCreateResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: pastDate,
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(pastCreateResult.IsSuccess, Is.True);
        Assert.That(pastCreateResult.Value.ExecutionDate, Is.EqualTo(pastDate));
    }

    [Test]
    public void UT_CTK_018_CreateRoutine_And_AddPlannedResource_ShouldTrimNotesAndReserveWithoutShortageWarning()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: "  Keep dry  ");

        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phân NPK", Guid.NewGuid()).Value;
        Assert.That(material.RecordStockReceipt(7.0000m, 10000m, _now).IsSuccess, Is.True);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Bình xịt", Guid.NewGuid()).Value;
        Assert.That(tool.RecordToolPurchase(3, 250000m, _now).IsSuccess, Is.True);

        var matOutcome = task.AddPlannedResource(material, 5.0000m, _now);
        var toolOutcome = task.AddPlannedResource(tool, 2m, _now);

        Assert.That(matOutcome.IsSuccess, Is.True);
        Assert.That(toolOutcome.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(task.IsInvitationActive, Is.False);
            Assert.That(task.Notes, Is.EqualTo("Keep dry"));
            Assert.That(task.Resources, Has.Count.EqualTo(2));
            Assert.That(matOutcome.Value.ShortageWarning, Is.Null);
            Assert.That(toolOutcome.Value.ShortageWarning, Is.Null);
            Assert.That(material.ReservedQuantity, Is.EqualTo(5.0000m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(1m));
        });
    }

    [Test]
    public void UT_CTK_019_AddPlannedResource_BoundaryAndTruncation_ShouldEnforceGuardsAndNotesLimit()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var task = CreateRoutineTask(orchardId, zone, season, stage);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Bình xịt", Guid.NewGuid()).Value;
        Assert.That(tool.RecordToolPurchase(3, 250000m, _now).IsSuccess, Is.True);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phân NPK", Guid.NewGuid()).Value;
        Assert.That(material.RecordStockReceipt(2.0000m, 10000m, _now).IsSuccess, Is.True);

        var fractionalTool = task.AddPlannedResource(tool, 1.5m, _now);
        var zeroTool = task.AddPlannedResource(tool, 0m, _now);
        var zeroMaterial = task.AddPlannedResource(material, 0m, _now);

        Assert.Multiple(() =>
        {
            Assert.That(fractionalTool.IsFailure, Is.True);
            Assert.That(fractionalTool.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
            Assert.That(zeroTool.IsFailure, Is.True);
            Assert.That(zeroTool.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
            Assert.That(zeroMaterial.IsFailure, Is.True);
            Assert.That(zeroMaterial.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
        });

        var toolShortage = task.AddPlannedResource(tool, 5m, _now);
        var materialShortage = task.AddPlannedResource(material, 4m, _now);

        Assert.That(toolShortage.IsSuccess, Is.True);
        Assert.That(materialShortage.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(toolShortage.Value.ShortageWarning, Is.Not.Null);
            Assert.That(toolShortage.Value.ShortageWarning!.ShortageQuantity, Is.EqualTo(2m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));

            Assert.That(materialShortage.Value.ShortageWarning, Is.Not.Null);
            Assert.That(materialShortage.Value.ShortageWarning!.ShortageQuantity, Is.EqualTo(2m));
            Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(-2m));
            Assert.That(material.ReservedQuantity, Is.EqualTo(4m));
        });

        Assert.That(task.Start(_now).IsSuccess, Is.True);
        var extraTool = InventoryItem.CreateReusableTool(orchardId, "Kéo", Guid.NewGuid()).Value;
        var lockedAdd = task.AddPlannedResource(extraTool, 1m, _now);
        Assert.That(lockedAdd.IsFailure, Is.True);
        Assert.That(lockedAdd.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));

        var longNotesTask = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            _today.AddDays(2),
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: "  " + new string('N', 1005) + "  ");

        Assert.That(longNotesTask.IsSuccess, Is.True);
        Assert.That(longNotesTask.Value.Notes, Is.EqualTo(new string('N', CareTask.MaxNotesLength)));
        Assert.That(longNotesTask.Value.Notes, Has.Length.EqualTo(CareTask.MaxNotesLength));
    }

    [Test]
    public void UT_CTK_024_UpdateNotes_OnCompletedVsTerminalDomainStates_ShouldAllowCompletedAndRejectVerifiedOrCancelled()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();

        var completedTask = CreateRoutineTask(orchardId, zone, season, stage, notes: "Initial completed note");
        Assert.That(completedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done").IsSuccess, Is.True);

        var completedUpdate = completedTask.UpdateNotes("  Completed domain note  ");
        Assert.That(completedUpdate.IsSuccess, Is.True);
        Assert.That(completedTask.Notes, Is.EqualTo("Completed domain note"));

        var verifiedTask = CreateRoutineTask(orchardId, zone, season, stage, notes: "Verified note");
        Assert.That(verifiedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var ownerId = Guid.NewGuid();
        Assert.That(verifiedTask.Verify(ownerId, ownerId, _now.AddHours(3)).IsSuccess, Is.True);

        var verifiedUpdate = verifiedTask.UpdateNotes("Rejected note");
        Assert.That(verifiedUpdate.IsFailure, Is.True);
        Assert.That(verifiedUpdate.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(verifiedTask.Notes, Is.EqualTo("Verified note"));

        var cancelledTask = CreateRoutineTask(orchardId, zone, season, stage, notes: "Cancelled note");
        Assert.That(cancelledTask.Cancel("Weather", _now).IsSuccess, Is.True);

        var cancelledUpdate = cancelledTask.UpdateNotes("Rejected note");
        Assert.That(cancelledUpdate.IsFailure, Is.True);
        Assert.That(cancelledUpdate.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(cancelledTask.Notes, Is.EqualTo("Cancelled note"));
    }

    [Test]
    public void UT_CTK_030_Cancel_DirectDomainCall_ShouldTrimReasonRejectBlankAndNotEnforce500CharLimit()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();

        var blankTask = CreateRoutineTask(orchardId, zone, season, stage);
        var emptyResult = blankTask.Cancel(string.Empty, _now);
        var nullResult = blankTask.Cancel(null!, _now);
        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(CareTaskErrors.CancellationReasonRequired));
            Assert.That(nullResult.IsFailure, Is.True);
            Assert.That(nullResult.Error, Is.EqualTo(CareTaskErrors.CancellationReasonRequired));
            Assert.That(blankTask.Status, Is.EqualTo(CareTaskStatus.Scheduled));
        });

        var trimmedTask = CreateRoutineTask(orchardId, zone, season, stage);
        var trimmedResult = trimmedTask.Cancel("  Trimmed direct reason  ", _now);
        Assert.That(trimmedResult.IsSuccess, Is.True);
        Assert.That(trimmedTask.CancellationReason, Is.EqualTo("Trimmed direct reason"));

        var longTask = CreateRoutineTask(orchardId, zone, season, stage);
        var longReason = new string('R', 501);
        var longResult = longTask.Cancel(longReason, _now);
        Assert.That(longResult.IsSuccess, Is.True);
        Assert.That(longTask.CancellationReason, Is.EqualTo(longReason));
        Assert.That(longTask.CancellationReason, Has.Length.EqualTo(501));
    }

    [Test]
    public void UT_CTK_031_Cancel_EdgeResourceConfigurations_ShouldReleaseSafelyWithoutUnderflow()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();

        var noResourceTask = CreateRoutineTask(orchardId, zone, season, stage);
        var noResCancel = noResourceTask.Cancel("No resources", _now, []);
        Assert.That(noResCancel.IsSuccess, Is.True);
        Assert.That(noResourceTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));

        var zeroReservedTool = InventoryItem.CreateReusableTool(orchardId, "Kéo hết hàng", Guid.NewGuid()).Value;
        var zeroReservedTask = CreateRoutineTask(orchardId, zone, season, stage);
        var shortageAdd = zeroReservedTask.AddPlannedResource(zeroReservedTool, 2m, _now);
        Assert.That(shortageAdd.IsSuccess, Is.True);
        Assert.That(shortageAdd.Value.Resource.ReservedQuantity, Is.EqualTo(0m));

        var zeroCancel = zeroReservedTask.Cancel("Shortage zero reserved", _now, null);
        Assert.That(zeroCancel.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(zeroReservedTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(zeroReservedTool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(zeroReservedTool.AvailableQuantity, Is.EqualTo(0m));
        });

        var partialTool = InventoryItem.CreateReusableTool(orchardId, "Bình phun một phần", Guid.NewGuid()).Value;
        Assert.That(partialTool.RecordToolPurchase(1, 100000m, _now).IsSuccess, Is.True);
        var partialTask = CreateRoutineTask(orchardId, zone, season, stage);
        var partialAdd = partialTask.AddPlannedResource(partialTool, 3m, _now);
        Assert.That(partialAdd.IsSuccess, Is.True);
        Assert.That(partialAdd.Value.Resource.ReservedQuantity, Is.EqualTo(1m));

        var unrelatedItem = InventoryItem.CreateConsumableMaterial(orchardId, "Phân lân không liên quan", Guid.NewGuid()).Value;
        Assert.That(unrelatedItem.RecordStockReceipt(25m, 10000m, _now).IsSuccess, Is.True);

        var partialCancel = partialTask.Cancel("Partial release with extra item", _now, [partialTool, unrelatedItem]);
        Assert.That(partialCancel.IsSuccess, Is.True);
        var trackedResource = partialTask.Resources.Single();
        Assert.Multiple(() =>
        {
            Assert.That(partialTask.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(partialTool.AvailableQuantity, Is.EqualTo(1m));
            Assert.That(partialTool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(trackedResource.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(trackedResource.PlannedQuantity, Is.EqualTo(3m));
            Assert.That(unrelatedItem.OnHandQuantity, Is.EqualTo(25m));
            Assert.That(unrelatedItem.ReservedQuantity, Is.EqualTo(0m));
        });

        var zeroReservedOmittedTask = CreateRoutineTask(orchardId, zone, season, stage);
        var omittedTool = InventoryItem.CreateReusableTool(orchardId, "Cuốc thiếu", Guid.NewGuid()).Value;
        Assert.That(zeroReservedOmittedTask.AddPlannedResource(omittedTool, 2m, _now).IsSuccess, Is.True);
        var omittedCancel = zeroReservedOmittedTask.Cancel("Dictionary omits zero-reserved item", _now, [unrelatedItem]);
        Assert.That(omittedCancel.IsSuccess, Is.True);
        Assert.That(omittedTool.ReservedQuantity, Is.EqualTo(0m));
    }

    [Test]
    public void UT_CSR_001_ReviewStageTransition_WhenSeasonClosedOrStageNotActive_ShouldFailFast()
    {
        var reviewDate = new DateOnly(2026, 4, 15);
        var stageStart = new DateOnly(2026, 3, 1);
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTwoStageBaseline(orchardId, varietyId, stageStart);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage1.Id,
            "Mùa vụ đóng",
            stageStart,
            new DateOnly(2026, 5, 31),
            baselineLifecycle: baseline,
            zone: zone).Value;
        Assert.That(season.ApplyCarePlan(baseline, stageStart, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = stageStart.AddDays(10) }).IsSuccess, Is.True);
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);

        typeof(CropSeason).GetProperty(nameof(CropSeason.Status))!.SetValue(season, CropSeasonStatus.Closed);

        var closedResult = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Observations",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: false);

        Assert.Multiple(() =>
        {
            Assert.That(closedResult.IsFailure, Is.True);
            Assert.That(closedResult.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));
            Assert.That(activeStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(activeStage.Reviews, Is.Empty);
        });

        var (_, _, closedViaMethodSeason, closedStage) = CreateRoutineContext(stageStart, new DateOnly(2026, 5, 31));
        Assert.That(closedViaMethodSeason.CloseSeason(new DateOnly(2026, 5, 1), allTasksFinishedOrCancelled: true).IsSuccess, Is.True);
        var closedMethodReview = closedViaMethodSeason.ReviewStageTransition(
            closedStage.Id,
            reviewDate,
            "Observations",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true);

        Assert.That(closedMethodReview.IsFailure, Is.True);
        Assert.That(closedMethodReview.Error, Is.EqualTo(CropSeasonErrors.SeasonNotActive));

        var (orchard2, zone2, activeSeason, stage1) = CreateRoutineContext(stageStart, new DateOnly(2026, 5, 31));
        var (b2, ls2, ss1, _, _, ot2) = CreateTwoStageBaseline(orchard2, Guid.NewGuid(), stageStart);
        var season2 = CropSeason.Create(zone2.Id, b2.VarietyId, ls2.Id, b2.Id, ss1.Id, "Mùa 2", stageStart, new DateOnly(2026, 5, 31), b2, zone2).Value;
        Assert.That(season2.ApplyCarePlan(b2, stageStart, new Dictionary<Guid, DateOnly> { [ot2.Id] = stageStart.AddDays(5) }).IsSuccess, Is.True);
        var firstStage = season2.Stages.First(s => s.SeasonalStageId == ss1.Id);
        Assert.That(season2.ReviewStageTransition(firstStage.Id, reviewDate, "Done", StageReviewDecision.Transition, null, null, true, b2).IsSuccess, Is.True);
        Assert.That(firstStage.Status, Is.EqualTo(CropSeasonStageStatus.Closed));

        var reviewClosedStage = season2.ReviewStageTransition(firstStage.Id, reviewDate.AddDays(1), "Retry closed stage", StageReviewDecision.Keep, "Reason", reviewDate.AddDays(5), true);
        Assert.That(reviewClosedStage.IsFailure, Is.True);
        Assert.That(reviewClosedStage.Error, Is.EqualTo(CropSeasonErrors.InvalidStageTransition));
        Assert.That(activeSeason.Status, Is.EqualTo(CropSeasonStatus.Active));
        Assert.That(stage1.Status, Is.EqualTo(CropSeasonStageStatus.Active));
    }

    [Test]
    public void UT_CSR_002_ReviewStageTransition_WithReviewDateAfterSeasonEndDate_ShouldReturnInvalidDates()
    {
        var stageStart = new DateOnly(2026, 3, 1);
        var seasonEnd = new DateOnly(2026, 5, 31);
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, _, _, oneTimeAction) = CreateTwoStageBaseline(orchardId, varietyId, stageStart);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id, "Mùa vụ 2026", stageStart, seasonEnd, baseline, zone).Value;
        Assert.That(season.ApplyCarePlan(baseline, stageStart, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = stageStart.AddDays(10) }).IsSuccess, Is.True);
        var activeStage = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);

        var afterEndResult = season.ReviewStageTransition(
            activeStage.Id,
            new DateOnly(2026, 6, 1),
            "Stage inspection ok",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: baseline);

        Assert.Multiple(() =>
        {
            Assert.That(afterEndResult.IsFailure, Is.True);
            Assert.That(afterEndResult.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(activeStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(activeStage.Reviews, Is.Empty);
        });

        var exactEndResult = season.ReviewStageTransition(
            activeStage.Id,
            seasonEnd,
            "Stage inspection at exact end date",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true,
            baselineLifecycle: baseline);

        Assert.That(exactEndResult.IsSuccess, Is.True);
        Assert.That(activeStage.Status, Is.EqualTo(CropSeasonStageStatus.Closed));
    }

    [Test]
    public void UT_CSR_004_ReviewStageTransition_KeepDecision_BlankReasonOrInvalidNextDate_ShouldFail()
    {
        var stageStart = new DateOnly(2026, 3, 1);
        var seasonEnd = new DateOnly(2026, 5, 31);
        var reviewDate = new DateOnly(2026, 4, 15);
        var (_, _, season, activeStage) = CreateRoutineContext(stageStart, seasonEnd);

        var whitespaceReason = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Quan sát thực địa",
            StageReviewDecision.Keep,
            reason: "   ",
            nextReviewDate: reviewDate.AddDays(5),
            allTasksFinishedOrCancelled: false);

        var equalDate = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Quan sát thực địa",
            StageReviewDecision.Keep,
            reason: "Valid reason",
            nextReviewDate: reviewDate,
            allTasksFinishedOrCancelled: false);

        var earlierDate = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Quan sát thực địa",
            StageReviewDecision.Keep,
            reason: "Valid reason",
            nextReviewDate: reviewDate.AddDays(-1),
            allTasksFinishedOrCancelled: false);

        var pastEndDate = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Quan sát thực địa",
            StageReviewDecision.Keep,
            reason: "Valid reason",
            nextReviewDate: new DateOnly(2026, 6, 1),
            allTasksFinishedOrCancelled: false);

        Assert.Multiple(() =>
        {
            Assert.That(whitespaceReason.IsFailure, Is.True);
            Assert.That(whitespaceReason.Error, Is.EqualTo(CropSeasonErrors.KeepReviewRequiresReasonAndNextDate));
            Assert.That(equalDate.IsFailure, Is.True);
            Assert.That(equalDate.Error, Is.EqualTo(CropSeasonErrors.KeepReviewRequiresReasonAndNextDate));
            Assert.That(earlierDate.IsFailure, Is.True);
            Assert.That(earlierDate.Error, Is.EqualTo(CropSeasonErrors.KeepReviewRequiresReasonAndNextDate));
            Assert.That(pastEndDate.IsFailure, Is.True);
            Assert.That(pastEndDate.Error, Is.EqualTo(CropSeasonErrors.InvalidDates));
            Assert.That(activeStage.Reviews, Is.Empty);
        });

        var exactEndBoundary = season.ReviewStageTransition(
            activeStage.Id,
            reviewDate,
            "Quan sát thực địa",
            StageReviewDecision.Keep,
            reason: "Valid reason",
            nextReviewDate: seasonEnd,
            allTasksFinishedOrCancelled: false);

        Assert.That(exactEndBoundary.IsSuccess, Is.True);
        Assert.That(exactEndBoundary.Value.NextReviewDate, Is.EqualTo(seasonEnd));
    }

    [Test]
    public void UT_CSR_007_ReviewStageTransition_KeepDecision_WithUnfinishedTasksFalse_ShouldKeepStageAndPreserveSchedule()
    {
        var today = new DateOnly(2026, 4, 1);
        var oneTimeDate = new DateOnly(2026, 4, 21);
        var reviewDate = new DateOnly(2026, 4, 25);
        var nextReviewDate = new DateOnly(2026, 5, 5);
        var seasonEndDate = new DateOnly(2026, 6, 30);

        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage1, sStage2, _, oneTimeAction) = CreateTwoStageBaseline(orchardId, varietyId, today);
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, baseline.Id, sStage1.Id, "Mùa vụ 2026", today, seasonEndDate, baseline, zone).Value;
        Assert.That(season.ApplyCarePlan(baseline, today, new Dictionary<Guid, DateOnly> { [oneTimeAction.Id] = oneTimeDate }).IsSuccess, Is.True);

        var currentStage = season.Stages.First(s => s.SeasonalStageId == sStage1.Id);
        var nextStage = season.Stages.First(s => s.SeasonalStageId == sStage2.Id);

        var snapExpectedCares = currentStage.ExpectedCares
            .Select(e => (e.CropSeasonStageId, e.Id, e.CareActionId, e.ExpectedDate))
            .ToList();
        Assert.That(snapExpectedCares, Has.Count.EqualTo(2));

        var reviewResult = season.ReviewStageTransition(
            currentStage.Id,
            reviewDate,
            observations: "  Hoa nở chưa đồng đều do thời tiết lạnh  ",
            decision: StageReviewDecision.Keep,
            reason: "  Kéo dài thêm 10 ngày để hoa nở tập trung  ",
            nextReviewDate: nextReviewDate,
            allTasksFinishedOrCancelled: false);

        Assert.That(reviewResult.IsSuccess, Is.True);
        var review = reviewResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(review.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(review.CropSeasonStageId, Is.EqualTo(currentStage.Id));
            Assert.That(review.ReviewDate, Is.EqualTo(reviewDate));
            Assert.That(review.FieldObservations, Is.EqualTo("Hoa nở chưa đồng đều do thời tiết lạnh"));
            Assert.That(review.Decision, Is.EqualTo(StageReviewDecision.Keep));
            Assert.That(review.Reason, Is.EqualTo("Kéo dài thêm 10 ngày để hoa nở tập trung"));
            Assert.That(review.NextReviewDate, Is.EqualTo(nextReviewDate));

            Assert.That(currentStage.Reviews, Has.Count.EqualTo(1));
            Assert.That(currentStage.Reviews, Does.Contain(review));
            Assert.That(currentStage.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(currentStage.EndDate, Is.Null);

            Assert.That(nextStage.Status, Is.EqualTo(CropSeasonStageStatus.NotStarted));
            Assert.That(nextStage.StartDate, Is.Null);
            Assert.That(nextStage.ExpectedCares, Is.Empty);

            var currentExpectedCares = currentStage.ExpectedCares
                .Select(e => (e.CropSeasonStageId, e.Id, e.CareActionId, e.ExpectedDate))
                .ToList();
            Assert.That(currentExpectedCares, Is.EqualTo(snapExpectedCares));
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
        });
    }

    [Test]
    public void UT_CSR_008_ReviewStageTransition_TransitionOnFinalStageWithoutNextStage_ShouldReturnInvalidStageTransition()
    {
        var today = new DateOnly(2026, 6, 1);
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, baseline.Id, sStage.Id, "Mùa vụ 2026", today, baselineLifecycle: baseline, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Giai đoạn 1", today.AddDays(30)).Value;
        Assert.That(season.ActivateInitialStage(sStage.Id, today).IsSuccess, Is.True);

        var snapStageId = stage.Id;
        var reviewResult = season.ReviewStageTransition(
            stage.Id,
            today.AddDays(15),
            "Đạt tiêu chí chuyển giai đoạn",
            StageReviewDecision.Transition,
            reason: null,
            nextReviewDate: null,
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.InvalidStageTransition));
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(season.Stages, Has.Count.EqualTo(1));
            var preserved = season.Stages.Single();
            Assert.That(preserved.Id, Is.EqualTo(snapStageId));
            Assert.That(preserved.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(preserved.StartDate, Is.EqualTo(today));
            Assert.That(preserved.EndDate, Is.Null);
            Assert.That(preserved.Reviews, Is.Empty);
            Assert.That(preserved.ExpectedCares, Is.Empty);
        });
    }

    [Test]
    public void UT_CSR_009_ReviewStageTransition_WithNonExistentStageId_ShouldReturnStageNotFound()
    {
        var today = new DateOnly(2026, 6, 1);
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var season = CropSeason.Create(zone.Id, varietyId, lStage.Id, baseline.Id, sStage.Id, "Mùa vụ 2026", today, baselineLifecycle: baseline, zone: zone).Value;
        var stage = season.AddStage(sStage.Id, 10, "Giai đoạn 1", today.AddDays(30)).Value;
        Assert.That(season.ActivateInitialStage(sStage.Id, today).IsSuccess, Is.True);

        var missingStageId = Guid.NewGuid();
        var snapStageId = stage.Id;
        var reviewResult = season.ReviewStageTransition(
            missingStageId,
            today.AddDays(5),
            "Quan sát định kỳ",
            StageReviewDecision.Keep,
            "Cần thêm thời gian theo dõi đọt",
            today.AddDays(20),
            allTasksFinishedOrCancelled: true);

        Assert.That(reviewResult.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(reviewResult.Error, Is.EqualTo(CropSeasonErrors.StageNotFound));
            Assert.That(season.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(season.Stages, Has.Count.EqualTo(1));
            var preserved = season.Stages.Single();
            Assert.That(preserved.Id, Is.EqualTo(snapStageId));
            Assert.That(preserved.Status, Is.EqualTo(CropSeasonStageStatus.Active));
            Assert.That(preserved.StartDate, Is.EqualTo(today));
            Assert.That(preserved.EndDate, Is.Null);
            Assert.That(preserved.Reviews, Is.Empty);
            Assert.That(preserved.ExpectedCares, Is.Empty);
        });
    }

    [Test]
    public void UT_CTK_033_ActivateAndDeactivateInvitation_ShouldTrimTokensWithoutHashingAndToggleFlag()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var task = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);

        var activateResult = task.ActivateInvitation("  dGVzdC10b2tlbi1oYXNo  ", "  cHJvdGVjdGVkLXRva2Vu  ");
        Assert.That(activateResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.IsInvitationActive, Is.True);
            Assert.That(task.InvitationTokenHash, Is.EqualTo("dGVzdC10b2tlbi1oYXNo"));
            Assert.That(task.InvitationProtectedToken, Is.EqualTo("cHJvdGVjdGVkLXRva2Vu"));
        });

        task.DeactivateInvitation();
        Assert.That(task.IsInvitationActive, Is.False);
    }

    [Test]
    public void UT_CTK_034_JoinWorker_WhenCompletedOrVerifiedOrInactiveInvitation_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var worker = Worker.Create(orchardId, "Nguyễn Văn Làm", "0912345678", _now).Value;
        var ownerId = Guid.NewGuid();

        var inactiveTask = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        var inactiveResult = inactiveTask.JoinWorker(worker, _now);
        Assert.That(inactiveResult.IsFailure, Is.True);
        Assert.That(inactiveResult.Error, Is.EqualTo(CareTaskErrors.InvitationInvalid));

        var completedTask = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        Assert.That(completedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done", worker.Id).IsSuccess, Is.True);

        var completedJoin = completedTask.JoinWorker(worker, _now.AddHours(3));
        Assert.That(completedJoin.IsFailure, Is.True);
        Assert.That(completedJoin.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(completedTask.AssignedWorkers, Is.Empty);

        var verifiedTask = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        Assert.That(verifiedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done", worker.Id).IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(ownerId, ownerId, _now.AddHours(4)).IsSuccess, Is.True);

        var verifiedJoin = verifiedTask.JoinWorker(worker, _now.AddHours(5));
        Assert.That(verifiedJoin.IsFailure, Is.True);
        Assert.That(verifiedJoin.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(verifiedTask.AssignedWorkers, Is.Empty);
    }

    [Test]
    public void UT_CTK_037_AddProgress_FromScheduledAndNoteTruncation_ShouldPromoteToInProgressAndTruncate()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var task = CreateRoutineTask(orchardId, zone, season, stage);
        var workerId = Guid.NewGuid();
        var updateTime = new DateTimeOffset(2026, 4, 16, 8, 30, 0, TimeSpan.FromHours(7));

        var firstProgress = task.AddProgress(workerId, updateTime, "  Applied fertilizer  ", ProgressIssue.None);
        Assert.That(firstProgress.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.StartedAt, Is.EqualTo(updateTime));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));
            Assert.That(firstProgress.Value.Note, Is.EqualTo("Applied fertilizer"));
        });

        var longProgress = task.AddProgress(workerId, updateTime.AddMinutes(10), new string('A', 1005), ProgressIssue.None);
        Assert.That(longProgress.IsSuccess, Is.True);
        Assert.That(longProgress.Value.Note, Has.Length.EqualTo(ProgressUpdate.MaxNoteLength));

        var blankProgress = task.AddProgress(workerId, updateTime.AddMinutes(20), "   ", ProgressIssue.None);
        Assert.That(blankProgress.IsFailure, Is.True);
        Assert.That(blankProgress.Error, Is.EqualTo(CareTaskErrors.TreatmentRequired));
    }

    [Test]
    public void UT_CTK_038_ReportCompletion_ShouldPersistAttachmentsWorkerAndDeactivateInvitation()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var task = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        Assert.That(task.ActivateInvitation("hash", "protected").IsSuccess, Is.True);
        Assert.That(task.Start(_now).IsSuccess, Is.True);

        var workerId = Guid.NewGuid();
        var completedAt = new DateTimeOffset(2026, 4, 16, 11, 0, 0, TimeSpan.FromHours(7));
        List<Guid> photoIds = [Guid.NewGuid(), Guid.NewGuid()];

        var reportResult = task.ReportCompletion(completedAt, photoIds, "  Task completed successfully  ", workerId);
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.CurrentCompletion, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CompletedAt, Is.EqualTo(completedAt));
            Assert.That(task.IsInvitationActive, Is.False);
            Assert.That(task.CurrentCompletion!.CompletedAt, Is.EqualTo(completedAt));
            Assert.That(task.CurrentCompletion.CompletionNotes, Is.EqualTo("Task completed successfully"));
            Assert.That(task.CurrentCompletion.CompletedByWorkerId, Is.EqualTo(workerId));
            Assert.That(task.CurrentCompletion.PhotoAttachmentIds, Is.EqualTo(photoIds));
        });
    }

    [Test]
    public void UT_CTK_039_ReportCompletion_FromInvalidStatusOrMissingPhotos_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var ownerId = Guid.NewGuid();

        var scheduledTask = CreateRoutineTask(orchardId, zone, season, stage);
        var scheduledResult = scheduledTask.ReportCompletion(_now, null, "Early complete", null);
        Assert.That(scheduledResult.IsFailure, Is.True);
        Assert.That(scheduledResult.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));

        var completedTask = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(completedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(completedTask.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()], "First").IsSuccess, Is.True);
        var completedResult = completedTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Duplicate");
        Assert.That(completedResult.IsFailure, Is.True);
        Assert.That(completedResult.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));

        var verifiedTask = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(verifiedTask.Start(_now).IsSuccess, Is.True);
        Assert.That(verifiedTask.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()], "First").IsSuccess, Is.True);
        Assert.That(verifiedTask.Verify(ownerId, ownerId, _now.AddHours(2)).IsSuccess, Is.True);
        var verifiedResult = verifiedTask.ReportCompletion(_now.AddHours(3), [Guid.NewGuid()], "After verify");
        Assert.That(verifiedResult.IsFailure, Is.True);
        Assert.That(verifiedResult.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));

        var cancelledTask = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(cancelledTask.Cancel("Cancelled", _now).IsSuccess, Is.True);
        var cancelledResult = cancelledTask.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()], "After cancel");
        Assert.That(cancelledResult.IsFailure, Is.True);
        Assert.That(cancelledResult.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));

        var inProgressTask = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(inProgressTask.Start(_now).IsSuccess, Is.True);
        var nullPhotos = inProgressTask.ReportCompletion(_now.AddHours(1), null, "Missing photos");
        var emptyPhotos = inProgressTask.ReportCompletion(_now.AddHours(1), [], "Empty photos");
        var emptyGuidPhoto = inProgressTask.ReportCompletion(_now.AddHours(1), [Guid.Empty], "Empty guid");
        Assert.Multiple(() =>
        {
            Assert.That(nullPhotos.IsFailure, Is.True);
            Assert.That(nullPhotos.Error, Is.EqualTo(CareTaskErrors.CompletionReportRequired));
            Assert.That(emptyPhotos.IsFailure, Is.True);
            Assert.That(emptyPhotos.Error, Is.EqualTo(CareTaskErrors.CompletionReportRequired));
            Assert.That(emptyGuidPhoto.IsFailure, Is.True);
            Assert.That(emptyGuidPhoto.Error, Is.EqualTo(CareTaskErrors.CompletionReportRequired));
            Assert.That(inProgressTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
        });
    }

    [Test]
    public void UT_CTK_042_RequestRework_OnWorkerTask_ShouldReactivateInvitationAndArchiveCompletion()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var ownerId = Guid.NewGuid();
        var workerTask = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        Assert.That(workerTask.ActivateInvitation("hash", "protected").IsSuccess, Is.True);
        Assert.That(workerTask.Start(_now).IsSuccess, Is.True);
        Assert.That(workerTask.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()], "First attempt").IsSuccess, Is.True);
        Assert.That(workerTask.IsInvitationActive, Is.False);

        var reworkResult = workerTask.RequestRework(ownerId, ownerId, "  Missed row 3 during spraying.  ", _now.AddHours(2));
        Assert.That(reworkResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(workerTask.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(workerTask.CurrentCompletion, Is.Null);
            Assert.That(workerTask.CompletionHistory, Has.Count.EqualTo(1));
            Assert.That(workerTask.CompletionHistory[0].ReworkReason, Is.EqualTo("Missed row 3 during spraying."));
            Assert.That(workerTask.ReworkReason, Is.EqualTo("Missed row 3 during spraying."));
            Assert.That(workerTask.IsInvitationActive, Is.True);
        });

        var personalTask = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Personal);
        Assert.That(personalTask.Start(_now).IsSuccess, Is.True);
        Assert.That(personalTask.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(personalTask.RequestRework(ownerId, ownerId, "Redo", _now.AddHours(2)).IsSuccess, Is.True);
        Assert.That(personalTask.IsInvitationActive, Is.False);
    }

    [Test]
    public void UT_CTK_043_Verify_NonOwnerRejectionAndNextExpectedDateCalculation_ShouldEnforceRules()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var ownerId = Guid.NewGuid();
        var nonOwnerId = Guid.NewGuid();
        var verifiedAt = new DateTimeOffset(2026, 4, 16, 14, 0, 0, TimeSpan.FromHours(7));
        var actualVerifiedDate = new DateOnly(2026, 4, 16);

        var task = CreateRoutineTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker, cycleIntervalDays: 14);
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Completed").IsSuccess, Is.True);

        var nonOwnerResult = task.Verify(nonOwnerId, ownerId, verifiedAt, resourceVerifications: null, actualVerifiedDate: actualVerifiedDate, totalLaborCost: 250000m);
        Assert.That(nonOwnerResult.IsFailure, Is.True);
        Assert.That(nonOwnerResult.Error, Is.EqualTo(CareTaskErrors.OnlyOwnerCanVerify));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        var ownerResult = task.Verify(ownerId, ownerId, verifiedAt, resourceVerifications: null, actualVerifiedDate: actualVerifiedDate, totalLaborCost: 250000m);
        Assert.That(ownerResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(task.VerifiedAt, Is.EqualTo(verifiedAt));
            Assert.That(task.VerifiedByUserId, Is.EqualTo(ownerId));
            Assert.That(task.TotalLaborCost, Is.EqualTo(250000m));
            Assert.That(task.NextExpectedDate, Is.EqualTo(new DateOnly(2026, 4, 30)));
            Assert.That(task.IsInvitationActive, Is.False);
        });

        var explicitDateTask = CreateRoutineTask(orchardId, zone, season, stage, cycleIntervalDays: 14);
        Assert.That(explicitDateTask.Start(_now).IsSuccess, Is.True);
        Assert.That(explicitDateTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        Assert.That(explicitDateTask.Verify(ownerId, ownerId, verifiedAt, null, new DateOnly(2026, 4, 10)).IsSuccess, Is.True);
        Assert.That(explicitDateTask.NextExpectedDate, Is.EqualTo(new DateOnly(2026, 4, 24)));

        var utcFallbackTask = CreateRoutineTask(orchardId, zone, season, stage, cycleIntervalDays: 14);
        Assert.That(utcFallbackTask.Start(_now).IsSuccess, Is.True);
        Assert.That(utcFallbackTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done").IsSuccess, Is.True);
        var utcBoundaryVerifiedAt = new DateTimeOffset(2026, 4, 16, 17, 30, 0, TimeSpan.Zero); // 2026-04-17 00:30 +07:00
        Assert.That(utcFallbackTask.Verify(ownerId, ownerId, utcBoundaryVerifiedAt, null, actualVerifiedDate: null).IsSuccess, Is.True);
        Assert.That(utcFallbackTask.NextExpectedDate, Is.EqualTo(new DateOnly(2026, 5, 1)));
    }

    [TestCase(-13, false)]
    [TestCase(-14, true)]
    public void Rf28_Verify_WhenNextOccurrenceExceedsCalendar_DoesNotChangeTask(int offset, bool succeeds)
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var ownerId = Guid.NewGuid();
        var task = CreateRoutineTask(orchardId, zone, season, stage, cycleIntervalDays: 14);
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()]).IsSuccess, Is.True);
        var result = task.Verify(ownerId, ownerId, _now.AddHours(2), actualVerifiedDate: DateOnly.MaxValue.AddDays(offset));
        Assert.That(result.IsSuccess, Is.EqualTo(succeeds));
        if (succeeds)
        {
            Assert.That(task.NextExpectedDate, Is.EqualTo(DateOnly.MaxValue));
            return;
        }

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.VerificationDateOutOfRange"));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.NextExpectedDate, Is.Null);
            Assert.That(task.VerifiedAt, Is.Null);
        });
    }

    [Test]
    public void Rf28_Verify_WhenStoredCycleExceedsCalendar_RejectsBeforeChangingTask()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var ownerId = Guid.NewGuid();
        var task = CreateRoutineTask(orchardId, zone, season, stage, cycleIntervalDays: int.MaxValue);
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddHours(1), [Guid.NewGuid()]).IsSuccess, Is.True);

        var result = task.Verify(ownerId, ownerId, _now.AddHours(2));
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NextOccurrenceDateOutOfRange));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.NextExpectedDate, Is.Null);
            Assert.That(task.VerifiedAt, Is.Null);
        });
    }

    [Test]
    public void UT_CTK_044_CreateCorrective_WithEmptyOrNullTreatment_ShouldReturnTreatmentRequired()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var finding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Sâu đục thân", affectedZoneId: zone.Id, affectedZone: zone).Value;

        var emptyResult = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            string.Empty,
            CareTaskTargetScope.Zone,
            _today,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);

        var nullResult = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            null!,
            CareTaskTargetScope.Zone,
            _today,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(CareTaskErrors.TreatmentRequired));
            Assert.That(nullResult.IsFailure, Is.True);
            Assert.That(nullResult.Error, Is.EqualTo(CareTaskErrors.TreatmentRequired));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
        });
    }

    [Test]
    public void UT_CTK_045_CreateCorrective_WithForeignOrResolvedFinding_ShouldReject()
    {
        var orchardId = Guid.NewGuid();
        var foreignOrchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var foreignZone = Zone.Create(foreignOrchardId, "Khu F", CreatePolygon(107.0, 11.0, 107.1, 11.1));

        var foreignFinding = Finding.Create(foreignOrchardId, _today, InspectionScope.Zone, "Foreign pest", affectedZoneId: foreignZone.Id, affectedZone: foreignZone).Value;
        var foreignResult = CareTask.CreateCorrective(
            orchardId,
            foreignFinding.Id,
            "Apply copper fungicide",
            CareTaskTargetScope.Zone,
            _today,
            finding: foreignFinding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
            Assert.That(foreignFinding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
        });

        var resolvedFinding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Resolved pest", affectedZoneId: zone.Id, affectedZone: zone).Value;
        Assert.That(resolvedFinding.Resolve(_today, "Already resolved").IsSuccess, Is.True);

        var resolvedResult = CareTask.CreateCorrective(
            orchardId,
            resolvedFinding.Id,
            "Apply copper fungicide",
            CareTaskTargetScope.Zone,
            _today,
            finding: resolvedFinding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.Multiple(() =>
        {
            Assert.That(resolvedResult.IsFailure, Is.True);
            Assert.That(resolvedResult.Error, Is.EqualTo(CareTaskErrors.TreatmentRequired));
            Assert.That(resolvedFinding.Status, Is.EqualTo(FindingStatus.Resolved));
        });
    }

    [Test]
    public void UT_CTK_046_CreateCorrective_ShouldInitializeScheduledStatusAndLinkFinding()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var finding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Nấm hồng", affectedZoneId: zone.Id, affectedZone: zone).Value;

        var result = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "Apply biological pesticide.",
            CareTaskTargetScope.Zone,
            _today,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(result.IsSuccess, Is.True);
        var task = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(task.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(task.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.FindingId, Is.EqualTo(finding.Id));
            Assert.That(task.ChosenTreatment, Is.EqualTo("Apply biological pesticide."));
            Assert.That(task.IsInvitationActive, Is.False);
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
        });
    }

    [Test]
    public void UT_CTK_047_AddProgress_WithMaterialShortageIssue_ShouldNotMutateInventoryOrReservation()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phân bón NPK 16-16-8", Guid.NewGuid(), conversionFactor: 1.0m).Value;
        Assert.That(material.RecordStockReceipt(100m, 500000m, _now.AddDays(-1)).IsSuccess, Is.True);

        var task = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(task.AddPlannedResource(material, 20.0000m, _now).IsSuccess, Is.True);
        var taskResource = task.Resources.Single(r => r.InventoryItemId == material.Id);
        Assert.That(task.Start(_now.AddMinutes(30)).IsSuccess, Is.True);

        var snapOnHand = material.OnHandQuantity;
        var snapReserved = material.ReservedQuantity;
        var snapAvailable = material.AvailableQuantity;
        var snapMaterialAvailable = material.MaterialAvailableQuantity;
        var snapDamaged = material.DamagedQuantity;
        var snapLost = material.LostQuantity;
        var snapRetired = material.RetiredQuantity;
        var snapMovementCount = material.Movements.Count;
        var snapResourceReserved = taskResource.ReservedQuantity;
        var snapResourcePlanned = taskResource.PlannedQuantity;

        var workerId = Guid.NewGuid();
        var updateTime = new DateTimeOffset(2026, 4, 16, 10, 0, 0, TimeSpan.FromHours(7));
        var progressResult = task.AddProgress(workerId, updateTime, "Thiếu vật tư bón phân NPK đợt 1", ProgressIssue.MaterialShortage);

        Assert.That(progressResult.IsSuccess, Is.True);
        var update = progressResult.Value;
        Assert.Multiple(() =>
        {
            Assert.That(update.IssueFlag, Is.EqualTo(ProgressIssue.MaterialShortage));
            Assert.That(update.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(update.WorkerId, Is.EqualTo(workerId));
            Assert.That(update.UpdateTime, Is.EqualTo(updateTime));
            Assert.That(update.Note, Is.EqualTo("Thiếu vật tư bón phân NPK đợt 1"));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));

            Assert.That(material.OnHandQuantity, Is.EqualTo(snapOnHand));
            Assert.That(material.ReservedQuantity, Is.EqualTo(snapReserved));
            Assert.That(material.AvailableQuantity, Is.EqualTo(snapAvailable));
            Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(snapMaterialAvailable));
            Assert.That(material.DamagedQuantity, Is.EqualTo(snapDamaged));
            Assert.That(material.LostQuantity, Is.EqualTo(snapLost));
            Assert.That(material.RetiredQuantity, Is.EqualTo(snapRetired));
            Assert.That(material.Movements, Has.Count.EqualTo(snapMovementCount));
            Assert.That(taskResource.ReservedQuantity, Is.EqualTo(snapResourceReserved));
            Assert.That(taskResource.PlannedQuantity, Is.EqualTo(snapResourcePlanned));
        });
    }

    [Test]
    public void UT_CTK_048_AddProgress_WithToolIssue_ShouldNotMutateToolPoolOrReservation()
    {
        var (orchardId, zone, season, stage) = CreateRoutineContext();
        var tool = InventoryItem.CreateReusableTool(orchardId, "Kéo cắt cành cán dài", Guid.NewGuid()).Value;
        Assert.That(tool.RecordToolPurchase(10, 150000m, _now.AddDays(-1)).IsSuccess, Is.True);

        var task = CreateRoutineTask(orchardId, zone, season, stage);
        Assert.That(task.AddPlannedResource(tool, 2.0000m, _now).IsSuccess, Is.True);
        var taskResource = task.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(task.Start(_now.AddMinutes(30)).IsSuccess, Is.True);

        var snapOnHand = tool.OnHandQuantity;
        var snapAvailable = tool.AvailableQuantity;
        var snapReserved = tool.ReservedQuantity;
        var snapDamaged = tool.DamagedQuantity;
        var snapLost = tool.LostQuantity;
        var snapRetired = tool.RetiredQuantity;
        var snapMovementCount = tool.Movements.Count;
        var snapResourceReserved = taskResource.ReservedQuantity;
        var snapResourcePlanned = taskResource.PlannedQuantity;

        var workerId = Guid.NewGuid();
        var updateTime = new DateTimeOffset(2026, 4, 16, 10, 30, 0, TimeSpan.FromHours(7));
        var progressResult = task.AddProgress(workerId, updateTime, "Kéo cắt cành bị mẻ lưỡi trong khi tỉa cành", ProgressIssue.ToolIssue);

        Assert.That(progressResult.IsSuccess, Is.True);
        var update = progressResult.Value;
        Assert.Multiple(() =>
        {
            Assert.That(update.IssueFlag, Is.EqualTo(ProgressIssue.ToolIssue));
            Assert.That(update.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(update.WorkerId, Is.EqualTo(workerId));
            Assert.That(update.UpdateTime, Is.EqualTo(updateTime));
            Assert.That(update.Note, Is.EqualTo("Kéo cắt cành bị mẻ lưỡi trong khi tỉa cành"));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));

            Assert.That(tool.OnHandQuantity, Is.EqualTo(snapOnHand));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(snapAvailable));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(snapReserved));
            Assert.That(tool.DamagedQuantity, Is.EqualTo(snapDamaged));
            Assert.That(tool.LostQuantity, Is.EqualTo(snapLost));
            Assert.That(tool.RetiredQuantity, Is.EqualTo(snapRetired));
            Assert.That(tool.Movements, Has.Count.EqualTo(snapMovementCount));
            Assert.That(taskResource.ReservedQuantity, Is.EqualTo(snapResourceReserved));
            Assert.That(taskResource.PlannedQuantity, Is.EqualTo(snapResourcePlanned));
        });
    }

    [Test]
    public void UT_CTK_049_CreateCorrective_FollowUpOnUnderTreatmentFinding_ShouldCreateNewTaskAndPreserveVerifiedTask()
    {
        var orchardId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var finding = Finding.Create(orchardId, new DateOnly(2026, 4, 10), InspectionScope.Zone, "Bọ xít muỗi", affectedZoneId: zone.Id, affectedZone: zone).Value;

        var executionDate1 = new DateOnly(2026, 4, 11);
        var startedAt1 = new DateTimeOffset(2026, 4, 11, 9, 0, 0, TimeSpan.FromHours(7));
        var completedAt1 = new DateTimeOffset(2026, 4, 11, 16, 0, 0, TimeSpan.FromHours(7));
        var verifiedAt1 = new DateTimeOffset(2026, 4, 12, 9, 0, 0, TimeSpan.FromHours(7));
        var reObservationDate = new DateOnly(2026, 4, 14);
        var executionDate2 = new DateOnly(2026, 4, 15);

        var careTask1 = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "Phun thuốc đặc trị bọ xít muỗi đợt 1",
            CareTaskTargetScope.Zone,
            executionDate1,
            CareTaskExecutionMethod.Personal,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone).Value;

        Assert.That(careTask1.Start(startedAt1).IsSuccess, Is.True);
        Assert.That(careTask1.ReportCompletion(completedAt1, [Guid.NewGuid()], "Hoàn thành phun thuốc đợt 1").IsSuccess, Is.True);
        Assert.That(careTask1.Verify(ownerId, ownerId, verifiedAt1).IsSuccess, Is.True);

        var reObsResult = finding.AddObservation(reObservationDate, "Bọ xít muỗi xuất hiện trở lại trên chồi non sau 3 ngày điều trị");
        Assert.That(reObsResult.IsSuccess, Is.True);
        Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
        Assert.That(finding.ResolvedDate, Is.Null);

        var snapTask1Id = careTask1.Id;
        var snapTask1Status = careTask1.Status;
        var snapTask1VerifiedAt = careTask1.VerifiedAt;

        var task2Result = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            "Phun thuốc sinh học tăng cường đợt 2",
            CareTaskTargetScope.Zone,
            executionDate2,
            CareTaskExecutionMethod.Personal,
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(task2Result.IsSuccess, Is.True);
        var careTask2 = task2Result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(careTask2.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(careTask2.Id, Is.Not.EqualTo(careTask1.Id));
            Assert.That(careTask2.FindingId, Is.EqualTo(finding.Id));
            Assert.That(careTask2.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(careTask2.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(careTask2.ExecutionDate, Is.EqualTo(executionDate2));
            Assert.That(careTask2.ChosenTreatment, Is.EqualTo("Phun thuốc sinh học tăng cường đợt 2"));

            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(finding.ResolvedDate, Is.Null);

            Assert.That(careTask1.Id, Is.EqualTo(snapTask1Id));
            Assert.That(careTask1.Status, Is.EqualTo(snapTask1Status));
            Assert.That(careTask1.VerifiedAt, Is.EqualTo(snapTask1VerifiedAt));
        });
    }

    [Test]
    public void UT_CTK_050_VerifiedCorrectiveTask_StartAndRequestRework_ShouldRejectReopening()
    {
        var orchardId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var executionDate = new DateOnly(2026, 4, 11);
        var startedAt = new DateTimeOffset(2026, 4, 11, 9, 0, 0, TimeSpan.FromHours(7));
        var completedAt = new DateTimeOffset(2026, 4, 11, 16, 0, 0, TimeSpan.FromHours(7));
        var verifiedAt = new DateTimeOffset(2026, 4, 12, 9, 0, 0, TimeSpan.FromHours(7));

        var finding1 = Finding.Create(orchardId, new DateOnly(2026, 4, 10), InspectionScope.Zone, "Bọ xít muỗi V1", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var verifiedTask1 = CareTask.CreateCorrective(orchardId, finding1.Id, "Điều trị ban đầu", CareTaskTargetScope.Zone, executionDate, CareTaskExecutionMethod.Personal, finding1, targetZoneId: zone.Id, targetZone: zone).Value;
        Assert.That(verifiedTask1.Start(startedAt).IsSuccess, Is.True);
        Assert.That(verifiedTask1.ReportCompletion(completedAt, [Guid.NewGuid()], "Hoàn thành").IsSuccess, Is.True);
        Assert.That(verifiedTask1.Verify(ownerId, ownerId, verifiedAt).IsSuccess, Is.True);

        var snapV1Id = verifiedTask1.Id;
        var snapV1Status = verifiedTask1.Status;
        var snapV1VerifiedAt = verifiedTask1.VerifiedAt;

        var startAfterVerify = verifiedTask1.Start(new DateTimeOffset(2026, 4, 15, 8, 0, 0, TimeSpan.FromHours(7)));
        Assert.Multiple(() =>
        {
            Assert.That(startAfterVerify.IsFailure, Is.True);
            Assert.That(startAfterVerify.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
            Assert.That(verifiedTask1.Id, Is.EqualTo(snapV1Id));
            Assert.That(verifiedTask1.Status, Is.EqualTo(snapV1Status));
            Assert.That(verifiedTask1.VerifiedAt, Is.EqualTo(snapV1VerifiedAt));
        });

        var finding2 = Finding.Create(orchardId, new DateOnly(2026, 4, 10), InspectionScope.Zone, "Bọ xít muỗi V2", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var verifiedTask2 = CareTask.CreateCorrective(orchardId, finding2.Id, "Điều trị ban đầu", CareTaskTargetScope.Zone, executionDate, CareTaskExecutionMethod.Personal, finding2, targetZoneId: zone.Id, targetZone: zone).Value;
        Assert.That(verifiedTask2.Start(startedAt).IsSuccess, Is.True);
        Assert.That(verifiedTask2.ReportCompletion(completedAt, [Guid.NewGuid()], "Hoàn thành").IsSuccess, Is.True);
        Assert.That(verifiedTask2.Verify(ownerId, ownerId, verifiedAt).IsSuccess, Is.True);

        var snapV2Id = verifiedTask2.Id;
        var snapV2Status = verifiedTask2.Status;
        var snapV2VerifiedAt = verifiedTask2.VerifiedAt;
        var snapV2ReworkReason = verifiedTask2.ReworkReason;

        var reworkAfterVerify = verifiedTask2.RequestRework(ownerId, ownerId, "Yêu cầu làm lại sau nghiệm thu", new DateTimeOffset(2026, 4, 15, 8, 30, 0, TimeSpan.FromHours(7)));
        Assert.Multiple(() =>
        {
            Assert.That(reworkAfterVerify.IsFailure, Is.True);
            Assert.That(reworkAfterVerify.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
            Assert.That(verifiedTask2.Id, Is.EqualTo(snapV2Id));
            Assert.That(verifiedTask2.Status, Is.EqualTo(snapV2Status));
            Assert.That(verifiedTask2.VerifiedAt, Is.EqualTo(snapV2VerifiedAt));
            Assert.That(verifiedTask2.ReworkReason, Is.EqualTo(snapV2ReworkReason));
        });
    }

    [Test]
    public void UT_CTK_051_JoinWorker_SingleWorker_ShouldRecordFieldsAndRetainScheduledAndActiveInvitation()
    {
        var today = new DateOnly(2026, 6, 1);
        var now = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.FromHours(7));
        var joinedAt = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.FromHours(7));

        var (orchardId, zone, season, stage) = CreateRoutineContext(today);
        var task = CreateRoutineTask(orchardId, zone, season, stage, today.AddDays(1), CareTaskExecutionMethod.Worker);
        Assert.That(task.ActivateInvitation("dGVzdC10b2tlbi1oYXNo", "cHJvdGVjdGVkLXRva2Vu").IsSuccess, Is.True);
        var worker = Worker.Create(orchardId, "Nguyễn Văn Làm", "0912345678", now).Value;

        var joinResult = task.JoinWorker(worker, joinedAt);
        Assert.That(joinResult.IsSuccess, Is.True);
        var assignedWorker = joinResult.Value;
        Assert.Multiple(() =>
        {
            Assert.That(assignedWorker.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(assignedWorker.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(assignedWorker.WorkerId, Is.EqualTo(worker.Id));
            Assert.That(assignedWorker.JoinedAt, Is.EqualTo(joinedAt));
            Assert.That(assignedWorker.CompletedAt, Is.Null);
            Assert.That(task.AssignedWorkers, Has.Count.EqualTo(1));
            var recordedWorker = task.AssignedWorkers.Single(w => w.Id == assignedWorker.Id);
            Assert.That(recordedWorker.WorkerId, Is.EqualTo(worker.Id));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.IsInvitationActive, Is.True);
        });
    }

    [Test]
    public void UT_CTK_052_JoinWorker_MultipleDistinctWorkers_ShouldKeepInvitationActiveAndRetainScheduled()
    {
        var today = new DateOnly(2026, 6, 1);
        var now = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.FromHours(7));
        var joinedAt1 = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.FromHours(7));
        var joinedAt2 = new DateTimeOffset(2026, 6, 1, 9, 30, 0, TimeSpan.FromHours(7));

        var (orchardId, zone, season, stage) = CreateRoutineContext(today);
        var task = CreateRoutineTask(orchardId, zone, season, stage, today.AddDays(1), CareTaskExecutionMethod.Worker);
        Assert.That(task.ActivateInvitation("dGVzdC10b2tlbi1oYXNo", "cHJvdGVjdGVkLXRva2Vu").IsSuccess, Is.True);

        var worker1 = Worker.Create(orchardId, "Nguyễn Văn Làm", "0912345678", now).Value;
        var worker2 = Worker.Create(orchardId, "Trần Thị Cần", "0987654321", now.AddMinutes(5)).Value;

        var joinResult1 = task.JoinWorker(worker1, joinedAt1);
        Assert.That(joinResult1.IsSuccess, Is.True);
        var child1 = joinResult1.Value;
        Assert.Multiple(() =>
        {
            Assert.That(child1.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(child1.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(child1.WorkerId, Is.EqualTo(worker1.Id));
            Assert.That(child1.JoinedAt, Is.EqualTo(joinedAt1));
            Assert.That(child1.CompletedAt, Is.Null);
            Assert.That(task.AssignedWorkers, Has.Count.EqualTo(1));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.IsInvitationActive, Is.True);
        });

        var joinResult2 = task.JoinWorker(worker2, joinedAt2);
        Assert.That(joinResult2.IsSuccess, Is.True);
        var child2 = joinResult2.Value;
        Assert.Multiple(() =>
        {
            Assert.That(child2.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(child2.Id, Is.Not.EqualTo(child1.Id));
            Assert.That(child2.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(child2.WorkerId, Is.EqualTo(worker2.Id));
            Assert.That(child2.JoinedAt, Is.EqualTo(joinedAt2));
            Assert.That(child2.CompletedAt, Is.Null);
            Assert.That(task.AssignedWorkers, Has.Count.EqualTo(2));
            var recordedChild1 = task.AssignedWorkers.Single(w => w.Id == child1.Id);
            Assert.That(recordedChild1.WorkerId, Is.EqualTo(worker1.Id));
            Assert.That(recordedChild1.JoinedAt, Is.EqualTo(joinedAt1));
            Assert.That(recordedChild1.CompletedAt, Is.Null);
            var recordedChild2 = task.AssignedWorkers.Single(w => w.Id == child2.Id);
            Assert.That(recordedChild2.WorkerId, Is.EqualTo(worker2.Id));
            Assert.That(recordedChild2.JoinedAt, Is.EqualTo(joinedAt2));
            Assert.That(recordedChild2.CompletedAt, Is.Null);
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.IsInvitationActive, Is.True);
        });
    }

    [Test]
    public void UT_CTK_053_ReportCompletion_WithMultipleAssignedWorkers_ShouldDeactivateInvitationAndRetainWorkerRecords()
    {
        var today = new DateOnly(2026, 6, 1);
        var now = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.FromHours(7));
        var joinedAt1 = new DateTimeOffset(2026, 6, 1, 8, 30, 0, TimeSpan.FromHours(7));
        var joinedAt2 = new DateTimeOffset(2026, 6, 1, 9, 0, 0, TimeSpan.FromHours(7));
        var startedAt = new DateTimeOffset(2026, 6, 1, 9, 30, 0, TimeSpan.FromHours(7));
        var completedAt = new DateTimeOffset(2026, 6, 1, 15, 0, 0, TimeSpan.FromHours(7));

        var (orchardId, zone, season, stage) = CreateRoutineContext(today);
        var task = CreateRoutineTask(orchardId, zone, season, stage, today.AddDays(1), CareTaskExecutionMethod.Worker);
        Assert.That(task.ActivateInvitation("dGVzdC10b2tlbi1oYXNo", "cHJvdGVjdGVkLXRva2Vu").IsSuccess, Is.True);

        var worker1 = Worker.Create(orchardId, "Nguyễn Văn Làm", "0912345678", now).Value;
        var worker2 = Worker.Create(orchardId, "Trần Thị Cần", "0987654321", now.AddMinutes(5)).Value;

        var join1 = task.JoinWorker(worker1, joinedAt1).Value;
        var join2 = task.JoinWorker(worker2, joinedAt2).Value;
        Assert.That(task.Start(startedAt).IsSuccess, Is.True);

        var snapChild1 = (join1.Id, join1.CareTaskId, join1.WorkerId, join1.JoinedAt, join1.CompletedAt);
        var snapChild2 = (join2.Id, join2.CareTaskId, join2.WorkerId, join2.JoinedAt, join2.CompletedAt);
        List<Guid> photoIds = [Guid.NewGuid()];

        var reportResult = task.ReportCompletion(completedAt, photoIds, "Hoàn thành tỉa cành đợt 1", actingWorkerId: worker1.Id);
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.CurrentCompletion, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CompletedAt, Is.EqualTo(completedAt));
            Assert.That(task.IsInvitationActive, Is.False);
            Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(worker1.Id));
            Assert.That(task.CurrentCompletion.CompletedAt, Is.EqualTo(completedAt));
            Assert.That(task.CurrentCompletion.CompletionNotes, Is.EqualTo("Hoàn thành tỉa cành đợt 1"));
            Assert.That(task.CurrentCompletion.PhotoAttachmentIds, Is.EqualTo(photoIds));
            Assert.That(task.AssignedWorkers, Has.Count.EqualTo(2));
            var retained1 = task.AssignedWorkers.Single(w => w.Id == snapChild1.Id);
            Assert.That(retained1.CareTaskId, Is.EqualTo(snapChild1.CareTaskId));
            Assert.That(retained1.WorkerId, Is.EqualTo(snapChild1.WorkerId));
            Assert.That(retained1.JoinedAt, Is.EqualTo(snapChild1.JoinedAt));
            Assert.That(retained1.CompletedAt, Is.EqualTo(snapChild1.CompletedAt));
            var retained2 = task.AssignedWorkers.Single(w => w.Id == snapChild2.Id);
            Assert.That(retained2.CareTaskId, Is.EqualTo(snapChild2.CareTaskId));
            Assert.That(retained2.WorkerId, Is.EqualTo(snapChild2.WorkerId));
            Assert.That(retained2.JoinedAt, Is.EqualTo(snapChild2.JoinedAt));
            Assert.That(retained2.CompletedAt, Is.EqualTo(snapChild2.CompletedAt));
        });
    }

    [Test]
    public void UT_CTK_054_AddProgress_AcrossMultipleDays_ShouldRetainInProgressAndStartedAt()
    {
        var today = new DateOnly(2026, 6, 1);
        var startedAt = new DateTimeOffset(2026, 6, 1, 8, 30, 0, TimeSpan.FromHours(7));
        var day1Time = new DateTimeOffset(2026, 6, 1, 16, 0, 0, TimeSpan.FromHours(7));
        var day2Time = new DateTimeOffset(2026, 6, 2, 16, 0, 0, TimeSpan.FromHours(7));
        var day3Time = new DateTimeOffset(2026, 6, 3, 15, 0, 0, TimeSpan.FromHours(7));

        var (orchardId, zone, season, stage) = CreateRoutineContext(today);
        var task = CreateRoutineTask(orchardId, zone, season, stage, today, CareTaskExecutionMethod.Worker);
        Assert.That(task.Start(startedAt).IsSuccess, Is.True);

        var p1 = task.AddProgress(null, day1Time, "Tiến độ ngày 1: làm đất 30%", ProgressIssue.None);
        Assert.That(p1.IsSuccess, Is.True);
        var c1 = p1.Value;
        var snapP1 = (c1.Id, c1.CareTaskId, c1.WorkerId, c1.UpdateTime, c1.Note, c1.IssueFlag);
        Assert.Multiple(() =>
        {
            Assert.That(c1.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(c1.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(c1.WorkerId, Is.Null);
            Assert.That(c1.UpdateTime, Is.EqualTo(day1Time));
            Assert.That(c1.Note, Is.EqualTo("Tiến độ ngày 1: làm đất 30%"));
            Assert.That(c1.IssueFlag, Is.EqualTo(ProgressIssue.None));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.StartedAt, Is.EqualTo(startedAt));
        });

        var p2 = task.AddProgress(null, day2Time, "Tiến độ ngày 2: làm đất 70%", ProgressIssue.None);
        Assert.That(p2.IsSuccess, Is.True);
        var c2 = p2.Value;
        var snapP2 = (c2.Id, c2.CareTaskId, c2.WorkerId, c2.UpdateTime, c2.Note, c2.IssueFlag);
        Assert.Multiple(() =>
        {
            Assert.That(c2.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(c2.Id, Is.Not.EqualTo(c1.Id));
            Assert.That(c2.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(c2.WorkerId, Is.Null);
            Assert.That(c2.UpdateTime, Is.EqualTo(day2Time));
            Assert.That(c2.Note, Is.EqualTo("Tiến độ ngày 2: làm đất 70%"));
            Assert.That(c2.IssueFlag, Is.EqualTo(ProgressIssue.None));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(2));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.StartedAt, Is.EqualTo(startedAt));
            var retainedP1 = task.ProgressUpdates.Single(p => p.Id == snapP1.Id);
            Assert.That(retainedP1.CareTaskId, Is.EqualTo(snapP1.CareTaskId));
            Assert.That(retainedP1.WorkerId, Is.EqualTo(snapP1.WorkerId));
            Assert.That(retainedP1.UpdateTime, Is.EqualTo(snapP1.UpdateTime));
            Assert.That(retainedP1.Note, Is.EqualTo(snapP1.Note));
            Assert.That(retainedP1.IssueFlag, Is.EqualTo(snapP1.IssueFlag));
        });

        var p3 = task.AddProgress(null, day3Time, "Tiến độ ngày 3: làm đất 100%, chuẩn bị hoàn thành", ProgressIssue.None);
        Assert.That(p3.IsSuccess, Is.True);
        var c3 = p3.Value;
        Assert.Multiple(() =>
        {
            Assert.That(c3.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(c3.Id, Is.Not.EqualTo(c1.Id));
            Assert.That(c3.Id, Is.Not.EqualTo(c2.Id));
            Assert.That(c3.CareTaskId, Is.EqualTo(task.Id));
            Assert.That(c3.WorkerId, Is.Null);
            Assert.That(c3.UpdateTime, Is.EqualTo(day3Time));
            Assert.That(c3.Note, Is.EqualTo("Tiến độ ngày 3: làm đất 100%, chuẩn bị hoàn thành"));
            Assert.That(c3.IssueFlag, Is.EqualTo(ProgressIssue.None));
            Assert.That(task.ProgressUpdates, Has.Count.EqualTo(3));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.StartedAt, Is.EqualTo(startedAt));
            var retainedP1 = task.ProgressUpdates.Single(p => p.Id == snapP1.Id);
            Assert.That(retainedP1.CareTaskId, Is.EqualTo(snapP1.CareTaskId));
            Assert.That(retainedP1.WorkerId, Is.EqualTo(snapP1.WorkerId));
            Assert.That(retainedP1.UpdateTime, Is.EqualTo(snapP1.UpdateTime));
            Assert.That(retainedP1.Note, Is.EqualTo(snapP1.Note));
            Assert.That(retainedP1.IssueFlag, Is.EqualTo(snapP1.IssueFlag));
            var retainedP2 = task.ProgressUpdates.Single(p => p.Id == snapP2.Id);
            Assert.That(retainedP2.CareTaskId, Is.EqualTo(snapP2.CareTaskId));
            Assert.That(retainedP2.WorkerId, Is.EqualTo(snapP2.WorkerId));
            Assert.That(retainedP2.UpdateTime, Is.EqualTo(snapP2.UpdateTime));
            Assert.That(retainedP2.Note, Is.EqualTo(snapP2.Note));
            Assert.That(retainedP2.IssueFlag, Is.EqualTo(snapP2.IssueFlag));
        });
    }

    [Test]
    public void UT_FND_001_FindingCreate_WithEmptyOrNullDescription_ShouldReturnObservationRequired()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var emptyResult = Finding.Create(orchardId, _today, InspectionScope.Zone, string.Empty, affectedZoneId: zone.Id, affectedZone: zone);
        var nullResult = Finding.Create(orchardId, _today, InspectionScope.Zone, null!, affectedZoneId: zone.Id, affectedZone: zone);

        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(FindingErrors.ObservationRequired));
            Assert.That(nullResult.IsFailure, Is.True);
            Assert.That(nullResult.Error, Is.EqualTo(FindingErrors.ObservationRequired));
        });
    }

    [Test]
    public void UT_FND_002_FindingCreate_AcrossZoneRowAndPlantScopes_ShouldPreserveDescriptionNotesAndOpenStatus()
    {
        var orchardId = Guid.NewGuid();
        var (zone, row, _, plant) = CreateSpatialHierarchy(orchardId, new DateOnly(2026, 3, 1), _today);

        var zoneResult = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            "  Aphids detected on leaves  ",
            "  Mild infestation  ",
            affectedZoneId: zone.Id,
            affectedZone: zone);

        var rowResult = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            "Aphids detected on leaves",
            "Mild infestation",
            affectedRowId: row.Id,
            affectedRow: row,
            affectedRowZone: zone);

        var plantResult = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            "Aphids detected on leaves",
            "Mild infestation",
            affectedPlantId: plant.Id,
            affectedPlant: plant);

        Assert.That(zoneResult.IsSuccess, Is.True);
        Assert.That(rowResult.IsSuccess, Is.True);
        Assert.That(plantResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(zoneResult.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(zoneResult.Value.ResolvedDate, Is.Null);
            Assert.That(zoneResult.Value.Description, Is.EqualTo("Aphids detected on leaves"));
            Assert.That(zoneResult.Value.Notes, Is.EqualTo("Mild infestation"));
            Assert.That(zoneResult.Value.AffectedZoneId, Is.EqualTo(zone.Id));
            Assert.That(zoneResult.Value.AffectedRowId, Is.Null);
            Assert.That(zoneResult.Value.AffectedPlantId, Is.Null);

            Assert.That(rowResult.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(rowResult.Value.ResolvedDate, Is.Null);
            Assert.That(rowResult.Value.AffectedScope, Is.EqualTo(InspectionScope.Row));
            Assert.That(rowResult.Value.AffectedRowId, Is.EqualTo(row.Id));
            Assert.That(rowResult.Value.AffectedZoneId, Is.Null);
            Assert.That(rowResult.Value.AffectedPlantId, Is.Null);

            Assert.That(plantResult.Value.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(plantResult.Value.ResolvedDate, Is.Null);
            Assert.That(plantResult.Value.AffectedScope, Is.EqualTo(InspectionScope.Plant));
            Assert.That(plantResult.Value.AffectedPlantId, Is.EqualTo(plant.Id));
            Assert.That(plantResult.Value.AffectedZoneId, Is.Null);
            Assert.That(plantResult.Value.AffectedRowId, Is.Null);
        });
    }

    [Test]
    public void UT_FND_003_FindingCreate_WithMismatchedIdsOrForeignRowAndPlant_ShouldFail()
    {
        var orchardId = Guid.NewGuid();
        var foreignOrchardId = Guid.NewGuid();

        var (zone, row, position, plant) = CreateSpatialHierarchy(orchardId, new DateOnly(2026, 3, 1), _today);
        var zone2 = Zone.Create(orchardId, "Khu 2", CreatePolygon(106.2, 10.2, 106.3, 10.3));
        var row2 = PlantingRow.Create(zone.Id, "Hàng 2", CreateLineString(106.1, 10.1, 106.2, 10.2));
        LinkRowToZone(row2, zone);
        var plant2 = Plant.Create(position.Id, Guid.NewGuid(), new DateOnly(2026, 3, 1), _today).Value;
        LinkPlantToPosition(plant2, position);

        var (foreignZone, foreignRow, _, foreignPlant) = CreateSpatialHierarchy(foreignOrchardId, new DateOnly(2026, 3, 1), _today, "ZF", "RF");

        var zoneMismatch = Finding.Create(orchardId, _today, InspectionScope.Zone, "Pest", affectedZoneId: zone.Id, affectedZone: zone2);
        var rowMismatch = Finding.Create(orchardId, _today, InspectionScope.Row, "Pest", affectedRowId: row.Id, affectedRow: row2, affectedRowZone: zone);
        var rowForeign = Finding.Create(orchardId, _today, InspectionScope.Row, "Pest", affectedRowId: foreignRow.Id, affectedRow: foreignRow, affectedRowZone: foreignZone);
        var plantMismatch = Finding.Create(orchardId, _today, InspectionScope.Plant, "Pest", affectedPlantId: plant.Id, affectedPlant: plant2);
        var plantForeign = Finding.Create(orchardId, _today, InspectionScope.Plant, "Pest", affectedPlantId: foreignPlant.Id, affectedPlant: foreignPlant);

        Assert.Multiple(() =>
        {
            Assert.That(zoneMismatch.IsFailure, Is.True);
            Assert.That(zoneMismatch.Error, Is.EqualTo(FindingErrors.InvalidScope));
            Assert.That(rowMismatch.IsFailure, Is.True);
            Assert.That(rowMismatch.Error, Is.EqualTo(FindingErrors.InvalidScope));
            Assert.That(rowForeign.IsFailure, Is.True);
            Assert.That(rowForeign.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));
            Assert.That(plantMismatch.IsFailure, Is.True);
            Assert.That(plantMismatch.Error, Is.EqualTo(FindingErrors.InvalidScope));
            Assert.That(plantForeign.IsFailure, Is.True);
            Assert.That(plantForeign.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));
        });
    }

    [Test]
    public void UT_FND_004_FindingResolve_DirectlyFromOpenMonitoring_ShouldTransitionAndAppendObservation()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var finding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Aphids", affectedZoneId: zone.Id, affectedZone: zone).Value;
        Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));

        var resolveResult = finding.Resolve(_today, "  Resolved after neem oil application.  ");
        Assert.That(resolveResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(finding.ResolvedDate, Is.EqualTo(_today));
            Assert.That(finding.Observations, Has.Count.EqualTo(1));
            var obs = finding.Observations.Single();
            Assert.That(obs.Observation, Is.EqualTo("Resolved after neem oil application."));
            Assert.That(obs.ObservationDate, Is.EqualTo(_today));
        });
    }

    [Test]
    public void UT_FND_006_FindingCreate_WithPlantScope_ShouldNotMutatePlantBiologicalLifecycle()
    {
        var orchardId = Guid.NewGuid();
        var (_, _, _, plant) = CreateSpatialHierarchy(orchardId, new DateOnly(2026, 3, 1), _today);

        var snapLifecycleStatus = plant.LifecycleStatus;
        var snapStatusEffectiveDate = plant.StatusEffectiveDate;
        var snapStatusReason = plant.StatusReason;
        var snapNotes = plant.Notes;
        var snapIsTerminal = plant.IsTerminal;

        var result = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            "  Bệnh rỉ sắt trên lá cây  ",
            "  Phát hiện vết đốm nâu rải rác  ",
            affectedPlantId: plant.Id,
            affectedPlant: plant);

        Assert.That(result.IsSuccess, Is.True);
        var finding = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(finding.AffectedScope, Is.EqualTo(InspectionScope.Plant));
            Assert.That(finding.AffectedPlantId, Is.EqualTo(plant.Id));
            Assert.That(finding.ResolvedDate, Is.Null);
            Assert.That(finding.Description, Is.EqualTo("Bệnh rỉ sắt trên lá cây"));
            Assert.That(finding.Notes, Is.EqualTo("Phát hiện vết đốm nâu rải rác"));

            Assert.That(plant.LifecycleStatus, Is.EqualTo(snapLifecycleStatus));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(snapStatusEffectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo(snapStatusReason));
            Assert.That(plant.Notes, Is.EqualTo(snapNotes));
            Assert.That(plant.IsTerminal, Is.EqualTo(snapIsTerminal));
        });
    }

    [Test]
    public void UT_FND_007_FindingAddObservation_InOpenAndUnderTreatment_ShouldTruncateAndPreserveStatus()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var observationDate = new DateOnly(2026, 4, 18);
        var standardText = "Vết đốm phấn trắng giảm dần sau xử lý";
        var longText = new string('A', 1005);

        var openStandard = Finding.Create(orchardId, _today, InspectionScope.Zone, "Bệnh phấn trắng", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var openStdRes = openStandard.AddObservation(observationDate, standardText);

        var openLong = Finding.Create(orchardId, _today, InspectionScope.Zone, "Bệnh phấn trắng", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var openLongRes = openLong.AddObservation(observationDate, longText);

        var treatStandard = Finding.Create(orchardId, _today, InspectionScope.Zone, "Bệnh phấn trắng", affectedZoneId: zone.Id, affectedZone: zone).Value;
        Assert.That(treatStandard.MarkUnderTreatment().IsSuccess, Is.True);
        var treatStdRes = treatStandard.AddObservation(observationDate, standardText);

        var treatLong = Finding.Create(orchardId, _today, InspectionScope.Zone, "Bệnh phấn trắng", affectedZoneId: zone.Id, affectedZone: zone).Value;
        Assert.That(treatLong.MarkUnderTreatment().IsSuccess, Is.True);
        var treatLongRes = treatLong.AddObservation(observationDate, longText);

        Assert.That(openStdRes.IsSuccess, Is.True);
        Assert.That(openLongRes.IsSuccess, Is.True);
        Assert.That(treatStdRes.IsSuccess, Is.True);
        Assert.That(treatLongRes.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(openStdRes.Value.FindingId, Is.EqualTo(openStandard.Id));
            Assert.That(openStdRes.Value.ObservationDate, Is.EqualTo(observationDate));
            Assert.That(openStdRes.Value.Observation, Is.EqualTo(standardText));
            Assert.That(openStandard.Observations, Has.Count.EqualTo(1));
            Assert.That(openStandard.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(openStandard.ResolvedDate, Is.Null);

            Assert.That(openLongRes.Value.FindingId, Is.EqualTo(openLong.Id));
            Assert.That(openLongRes.Value.ObservationDate, Is.EqualTo(observationDate));
            Assert.That(openLongRes.Value.Observation, Has.Length.EqualTo(FindingObservation.MaxObservationLength));
            Assert.That(openLong.Observations, Has.Count.EqualTo(1));
            Assert.That(openLong.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(openLong.ResolvedDate, Is.Null);

            Assert.That(treatStdRes.Value.FindingId, Is.EqualTo(treatStandard.Id));
            Assert.That(treatStdRes.Value.ObservationDate, Is.EqualTo(observationDate));
            Assert.That(treatStdRes.Value.Observation, Is.EqualTo(standardText));
            Assert.That(treatStandard.Observations, Has.Count.EqualTo(1));
            Assert.That(treatStandard.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(treatStandard.ResolvedDate, Is.Null);

            Assert.That(treatLongRes.Value.FindingId, Is.EqualTo(treatLong.Id));
            Assert.That(treatLongRes.Value.ObservationDate, Is.EqualTo(observationDate));
            Assert.That(treatLongRes.Value.Observation, Has.Length.EqualTo(FindingObservation.MaxObservationLength));
            Assert.That(treatLong.Observations, Has.Count.EqualTo(1));
            Assert.That(treatLong.Status, Is.EqualTo(FindingStatus.UnderTreatment));
            Assert.That(treatLong.ResolvedDate, Is.Null);
        });
    }

    [Test]
    public void UT_FND_008_FindingAddObservation_InvalidTextOrResolvedState_ShouldFailAndPreserveState()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var observationDate = new DateOnly(2026, 4, 18);

        var openEmpty = Finding.Create(orchardId, _today, InspectionScope.Zone, "Rầy nâu", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var emptyResult = openEmpty.AddObservation(observationDate, string.Empty);

        var openWhitespace = Finding.Create(orchardId, _today, InspectionScope.Zone, "Rầy nâu", affectedZoneId: zone.Id, affectedZone: zone).Value;
        var whitespaceResult = openWhitespace.AddObservation(observationDate, "   ");

        var resolvedFinding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Rầy nâu", affectedZoneId: zone.Id, affectedZone: zone).Value;
        Assert.That(resolvedFinding.Resolve(_today, null).IsSuccess, Is.True);
        var resolvedObsResult = resolvedFinding.AddObservation(new DateOnly(2026, 4, 17), "Ghi chú quan sát sau khi đã đóng hồ sơ bất thường");

        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(FindingErrors.ObservationRequired));
            Assert.That(openEmpty.Observations, Is.Empty);
            Assert.That(openEmpty.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(openEmpty.ResolvedDate, Is.Null);

            Assert.That(whitespaceResult.IsFailure, Is.True);
            Assert.That(whitespaceResult.Error, Is.EqualTo(FindingErrors.ObservationRequired));
            Assert.That(openWhitespace.Observations, Is.Empty);
            Assert.That(openWhitespace.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(openWhitespace.ResolvedDate, Is.Null);

            Assert.That(resolvedObsResult.IsFailure, Is.True);
            Assert.That(resolvedObsResult.Error, Is.EqualTo(FindingErrors.AlreadyResolved));
            Assert.That(resolvedFinding.Observations, Is.Empty);
            Assert.That(resolvedFinding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(resolvedFinding.ResolvedDate, Is.EqualTo(_today));
        });
    }

    [Test]
    public void UT_INS_006_InspectionResultCreate_WithRowScope_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var (zone, row, _, _) = CreateSpatialHierarchy(orchardId, new DateOnly(2026, 3, 1), _today);

        var result = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetRowId: row.Id,
            targetRow: row,
            targetRowZone: zone,
            notes: "Kiem tra hang cay so 1");

        Assert.That(result.IsSuccess, Is.True);
        var inspection = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(inspection.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(inspection.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(inspection.InspectionDate, Is.EqualTo(_today));
            Assert.That(inspection.Scope, Is.EqualTo(InspectionScope.Row));
            Assert.That(inspection.TargetRowId, Is.EqualTo(row.Id));
            Assert.That(inspection.TargetZoneId, Is.Null);
            Assert.That(inspection.TargetPlantId, Is.Null);
            Assert.That(inspection.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(inspection.Notes, Is.EqualTo("Kiem tra hang cay so 1"));
        });
    }

    [Test]
    public void UT_INS_007_InspectionResultCreate_WithForeignOrMismatchedRow_ShouldFail()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var (zoneA, rowA, _, _) = CreateSpatialHierarchy(orchardA, new DateOnly(2026, 3, 1), _today, "ZA", "RA1");
        var rowA2 = PlantingRow.Create(zoneA.Id, "Hàng A2", CreateLineString(106.03, 10.03, 106.04, 10.04));
        LinkRowToZone(rowA2, zoneA);
        var (zoneB, rowB, _, _) = CreateSpatialHierarchy(orchardB, new DateOnly(2026, 3, 1), _today, "ZB", "RB01");

        var foreignRowResult = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Row,
            InspectionOutcome.AbnormalityFound,
            todayInVietnam: _today,
            targetRowId: rowB.Id,
            targetRow: rowB,
            targetRowZone: zoneB);

        var mismatchedRowResult = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Row,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetRowId: rowA.Id,
            targetRow: rowA2,
            targetRowZone: zoneA);

        Assert.Multiple(() =>
        {
            Assert.That(foreignRowResult.IsFailure, Is.True);
            Assert.That(foreignRowResult.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));
            Assert.That(mismatchedRowResult.IsFailure, Is.True);
            Assert.That(mismatchedRowResult.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));
        });
    }

    [Test]
    public void UT_INS_008_InspectionResultCreate_WithPlantScope_ShouldInitializeCorrectlyAndTruncateNotes()
    {
        var orchardId = Guid.NewGuid();
        var (_, _, _, plant) = CreateSpatialHierarchy(orchardId, _today, _today);

        var fineResult = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetPlantId: plant.Id,
            targetPlant: plant,
            notes: "Kiem tra goc cay");

        Assert.That(fineResult.IsSuccess, Is.True);
        var inspection = fineResult.Value;
        Assert.Multiple(() =>
        {
            Assert.That(inspection.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(inspection.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(inspection.InspectionDate, Is.EqualTo(_today));
            Assert.That(inspection.Scope, Is.EqualTo(InspectionScope.Plant));
            Assert.That(inspection.TargetPlantId, Is.EqualTo(plant.Id));
            Assert.That(inspection.TargetZoneId, Is.Null);
            Assert.That(inspection.TargetRowId, Is.Null);
            Assert.That(inspection.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(inspection.Notes, Is.EqualTo("Kiem tra goc cay"));
        });

        var abnormalLongNotesResult = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.AbnormalityFound,
            todayInVietnam: _today,
            targetPlantId: plant.Id,
            targetPlant: plant,
            notes: "  " + new string('X', 1005) + "  ");

        Assert.That(abnormalLongNotesResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(abnormalLongNotesResult.Value.Result, Is.EqualTo(InspectionOutcome.AbnormalityFound));
            Assert.That(abnormalLongNotesResult.Value.Notes, Has.Length.EqualTo(InspectionResult.MaxNotesLength));
        });
    }

    [Test]
    public void UT_INS_009_InspectionResultCreate_WithForeignPlantOrMismatchedPlantId_ShouldFail()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var (_, _, positionA, plantA) = CreateSpatialHierarchy(orchardA, _today, _today, "ZA", "RA1");
        var plantA2 = Plant.Create(positionA.Id, Guid.NewGuid(), _today, _today).Value;
        LinkPlantToPosition(plantA2, positionA);
        var (_, _, _, plantB) = CreateSpatialHierarchy(orchardB, _today, _today, "ZB", "RB01");

        var foreignPlantResult = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.AbnormalityFound,
            todayInVietnam: _today,
            targetPlantId: plantB.Id,
            targetPlant: plantB);

        var mismatchedPlantResult = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetPlantId: plantA.Id,
            targetPlant: plantA2);

        var invalidOutcomeResult = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Plant,
            (InspectionOutcome)999,
            todayInVietnam: _today,
            targetPlantId: plantA.Id,
            targetPlant: plantA);

        Assert.Multiple(() =>
        {
            Assert.That(foreignPlantResult.IsFailure, Is.True);
            Assert.That(foreignPlantResult.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));
            Assert.That(mismatchedPlantResult.IsFailure, Is.True);
            Assert.That(mismatchedPlantResult.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));
            Assert.That(invalidOutcomeResult.IsFailure, Is.True);
            Assert.That(invalidOutcomeResult.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));
        });
    }
}
