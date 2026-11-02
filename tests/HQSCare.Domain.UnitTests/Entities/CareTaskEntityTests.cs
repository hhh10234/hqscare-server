using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CareTaskEntityTests
{
    private static readonly DateOnly _today = new(2026, 10, 25);
    private static readonly DateTimeOffset _now = new(2026, 10, 25, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static LineString CreateLineString(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);
    }

    private sealed record MovementSnapshot(
        Guid Id,
        Guid InventoryItemId,
        MovementType MovementType,
        DateTimeOffset MovementDate,
        decimal Quantity,
        decimal? PackageQuantity,
        decimal? UnitPrice,
        decimal? Amount,
        MovementSourceType SourceType,
        Guid? SourceReferenceId,
        ToolStatus? FromToolStatus,
        ToolStatus? ToToolStatus,
        string? Reason,
        string? Note);

    private static List<MovementSnapshot> SnapshotMovements(InventoryItem item)
    {
        return item.Movements.Select(m => new MovementSnapshot(
            m.Id,
            m.InventoryItemId,
            m.MovementType,
            m.MovementDate,
            m.Quantity,
            m.PackageQuantity,
            m.UnitPrice,
            m.Amount,
            m.SourceType,
            m.SourceReferenceId,
            m.FromToolStatus,
            m.ToToolStatus,
            m.Reason,
            m.Note)).ToList();
    }

    private static (Guid orchardId, Zone zone, CropSeason season, CropSeasonStage stage) CreateValidRoutineContext(Guid? specifiedOrchardId = null)
    {
        var orchardId = specifiedOrchardId ?? Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        var season = seasonResult.Value;
        var stageResult = season.AddStage(sStage.Id, 10, "Giai đoạn 1", _today.AddDays(30));
        Assert.That(stageResult.IsSuccess, Is.True);
        var stage = stageResult.Value;
        return (orchardId, zone, season, stage);
    }

    private static CareTask CreateValidRoutineCareTask(
        Guid orchardId,
        Zone zone,
        CropSeason season,
        CropSeasonStage stage,
        DateOnly? executionDate = null,
        CareTaskExecutionMethod executionMethod = CareTaskExecutionMethod.Personal,
        string? notes = null)
    {
        var taskResult = CareTask.CreateRoutine(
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
            notes: notes);
        Assert.That(taskResult.IsSuccess, Is.True);
        return taskResult.Value;
    }

    [Test]
    public void CreateRoutine_WithValidParameters_ShouldInitializeCorrectly()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var result = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            workInstructions: "Bon phan NPK dot 1",
            notes: "Ghi chu cong viec",
            cycleIntervalDays: 14);

        Assert.That(result.IsSuccess, Is.True);
        var task = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(task.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(task.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(task.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(task.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(task.TargetZoneId, Is.EqualTo(zone.Id));
            Assert.That(task.CropSeasonId, Is.EqualTo(season.Id));
            Assert.That(task.CropSeasonStageId, Is.EqualTo(stage.Id));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(task.CycleIntervalDays, Is.EqualTo(14));
            Assert.That(task.IsInvitationActive, Is.False);
            Assert.That(task.CompletionPayload, Is.Null);
        });
    }

    [Test]
    public void CreateRoutine_WithoutCropSeasonId_ShouldReturnCropSeasonRequiredError()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var result = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            cropSeasonId: null,
            cropSeasonStageId: null,
            targetZoneId: zoneId);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CropSeasonRequired));
    }

    [Test]
    public void CreateCorrective_WithValidParameters_ShouldTransitionFindingToUnderTreatment()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));
        var finding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Sau rom", affectedZoneId: zone.Id, affectedZone: zone).Value;

        Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));

        var result = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            chosenTreatment: "Phun thuoc tru sau sinh hoc",
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            finding: finding,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(result.IsSuccess, Is.True);
        var task = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(task.TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(task.FindingId, Is.EqualTo(finding.Id));
            Assert.That(task.ChosenTreatment, Is.EqualTo("Phun thuoc tru sau sinh hoc"));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));
        });
    }

    [Test]
    public void CreateCorrective_WithoutTreatment_ShouldReturnTreatmentRequiredError()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var result = CareTask.CreateCorrective(
            orchardId,
            Guid.NewGuid(),
            chosenTreatment: "   ",
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            targetZoneId: zoneId);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.TreatmentRequired));
    }

    [Test]
    public void AddPlannedResource_ForMaterialAndTool_ShouldUpdateReservationsCorrectly()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 10000m, _now);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo Cat", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(10, 50000m, _now);

        // Add planned material
        var matResult = task.AddPlannedResource(material, 30m, _now);
        Assert.That(matResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(material.ReservedQuantity, Is.EqualTo(30m));
            Assert.That(task.Resources, Has.Count.EqualTo(1));
        });

        // Add planned tool
        var toolResult = task.AddPlannedResource(tool, 4m, _now);
        Assert.That(toolResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(tool.ReservedQuantity, Is.EqualTo(4m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(6m));
            Assert.That(task.Resources, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void FSM_Start_ReportCompletion_RequestRework_ReportCompletion_Verify_Lifecycle()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var workerUserId = Guid.NewGuid();

        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            executionMethod: CareTaskExecutionMethod.Worker,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            cycleIntervalDays: 7);
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan Huu Co", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 15000m, _now);
        task.AddPlannedResource(material, 20m, _now);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Binh Phun", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 200000m, _now);
        task.AddPlannedResource(tool, 2m, _now);

        // 1. Start
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
        var startResult = task.Start(_now);
        Assert.That(startResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));

        // Attempting to add planned resource after start must fail
        var lateResource = task.AddPlannedResource(material, 5m, _now);
        Assert.That(lateResource.IsFailure, Is.True);
        Assert.That(lateResource.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));

        // 2. Add progress
        var progressResult = task.AddProgress(workerUserId, _now.AddHours(2), "Hoan thanh 50% dien tich");
        Assert.That(progressResult.IsSuccess, Is.True);
        Assert.That(task.ProgressUpdates, Has.Count.EqualTo(1));

        // 3. Report completion 1st time
        var photo1 = Guid.NewGuid();
        var comp1Result = task.ReportCompletion(_now.AddHours(4), [photo1], "Hoan thanh cong viec lan 1", workerUserId);
        Assert.That(comp1Result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CurrentCompletion, Is.Not.Null);
            Assert.That(task.CurrentCompletion!.CompletionNotes, Is.EqualTo("Hoan thanh cong viec lan 1"));
            Assert.That(task.CompletionHistory, Is.Empty);
        });

        // 4. Owner requests rework
        var reworkResult = task.RequestRework(ownerUserId, ownerUserId, "Lam chua dat, con sot 3 hang cay", _now.AddHours(5));
        Assert.That(reworkResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(task.CurrentCompletion, Is.Null);
            Assert.That(task.CompletionHistory, Has.Count.EqualTo(1));
            Assert.That(task.ReworkReason, Is.EqualTo("Lam chua dat, con sot 3 hang cay"));
        });

        // 5. Report completion 2nd time
        var photo2 = Guid.NewGuid();
        var comp2Result = task.ReportCompletion(_now.AddHours(7), [photo1, photo2], "Da lam lai 3 hang cay", workerUserId);
        Assert.That(comp2Result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
            Assert.That(task.CurrentCompletion, Is.Not.Null);
            Assert.That(task.CompletionHistory, Has.Count.EqualTo(1));
        });

        // 6. Owner verifies with W2-R Inventory reconciliation
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, actualQuantityUsed: 18m),
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 2m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var nonOwnerVerify = task.Verify(workerUserId, ownerUserId, _now.AddHours(8), verifications);
        Assert.That(nonOwnerVerify.IsFailure, Is.True);
        Assert.That(nonOwnerVerify.Error, Is.EqualTo(CareTaskErrors.OnlyOwnerCanVerify));

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(8), verifications, totalLaborCost: 500000m);
        Assert.That(verifyResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(task.VerifiedByUserId, Is.EqualTo(ownerUserId));
            Assert.That(task.TotalLaborCost, Is.EqualTo(500000m));
            Assert.That(task.NextExpectedDate, Is.Not.Null);

            // Material: 20 planned released, 18 consumed from 100 on hand => 82 on hand, 0 reserved
            Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(material.OnHandQuantity, Is.EqualTo(82m));

            // Tool: 2 reserved returned to available => 5 available, 0 reserved
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
        });
    }

    [Test]
    public void Verify_WithToolQuantityMismatch_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now);
        task.AddPlannedResource(tool, 3m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        // Returned 2, damaged 0, lost 0 => sum 2 != planned 3
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 2m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.ToolQuantityMismatch));
    }

    [Test]
    public void Cancel_WhenScheduled_ShouldReleaseReservationsAndCancelTask()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Cuoc", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(3, 80000m, _now);
        task.AddPlannedResource(tool, 2m, _now);

        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));

        var cancelResult = task.Cancel("Mua bao lon khong the thi cong", _now.AddHours(1), [material, tool]);
        Assert.That(cancelResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(task.CancellationReason, Is.EqualTo("Mua bao lon khong the thi cong"));
            Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(3m));
        });
    }

    [Test]
    public void Verify_MissingResourceRecords_MustReject()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Cuoc", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now);
        task.AddPlannedResource(tool, 2m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        // Only verifying material, missing tool verification record
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, 10m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
    }

    [Test]
    public void Verify_NegativeActual_MustRejectWithoutRelease()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, -5m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));
    }

    [Test]
    public void Cancel_MustNotLeaveOwnReservations()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        // Cancel without inventoryItems must fail because ReservedQuantity > 0
        var cancelResult = task.Cancel("Huy vi mua", _now.AddHours(1), null);
        Assert.That(cancelResult.IsFailure, Is.True);
        Assert.That(cancelResult.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));
    }

    [Test]
    public void Verified_TaskNotes_MustBeImmutable()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, notes: "Ghi chu ban dau");

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");
        var verifyRes = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3));
        Assert.That(verifyRes.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));

        var updateNotesRes = task.UpdateNotes("Ghi chu bi sua sau khi verified");
        Assert.That(updateNotesRes.IsFailure, Is.True);
        Assert.That(updateNotesRes.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(task.Notes, Is.EqualTo("Ghi chu ban dau"));
    }

    [Test]
    public void JoinWorker_Requires_ActiveInvitation()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var task = CreateValidRoutineCareTask(
            orchardId,
            zone,
            season,
            stage,
            executionMethod: CareTaskExecutionMethod.Worker);

        var worker = Worker.Create(orchardId, "Nguyen Van A", "0912345678", _now).Value;

        // IsInvitationActive is false initially
        Assert.That(task.IsInvitationActive, Is.False);
        var joinRes = task.JoinWorker(worker, _now);
        Assert.That(joinRes.IsFailure, Is.True);
        Assert.That(joinRes.Error, Is.EqualTo(CareTaskErrors.InvitationInvalid));
        Assert.That(task.AssignedWorkers, Is.Empty);

        // Activate invitation and try again
        task.ActivateInvitation("hash_123", "token_123");
        Assert.That(task.IsInvitationActive, Is.True);
        var joinSuccess = task.JoinWorker(worker, _now);
        Assert.That(joinSuccess.IsSuccess, Is.True);
        Assert.That(task.AssignedWorkers, Has.Count.EqualTo(1));
    }

    [Test]
    public void Rejected_CorrectiveCreation_MustNotChangeFinding()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));
        var finding = Finding.Create(orchardId, _today, InspectionScope.Zone, "Sau benh", affectedZoneId: zone.Id, affectedZone: zone).Value;

        Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));

        // Create with mismatched scope / null targetZoneId should fail
        var result = CareTask.CreateCorrective(
            orchardId,
            finding.Id,
            chosenTreatment: "Xu ly thuoc",
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(1),
            finding: finding,
            targetZoneId: null); // missing target zone id

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
        // Finding status must remain OpenMonitoring!
        Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
    }

    [Test]
    public void Shortage_Task_B_MustNotRelease_Task_A_Tool()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var tool = InventoryItem.CreateReusableTool(orchardId, "May Bom", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(2, 500000m, _now); // OnHand=2, Available=2

        var taskA = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        var taskB = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Task A plans 2 tools -> reserves 2 tools. Available=0, Reserved=2
        var resA = taskA.AddPlannedResource(tool, 2m, _now);
        Assert.That(resA.IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));

        // Task B plans 2 tools -> available is 0, so reserved for B is 0 (shortage warning, but success)
        var resB = taskB.AddPlannedResource(tool, 2m, _now);
        Assert.That(resB.IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m)); // Task A's 2 tools still reserved!

        // Task B cancels -> must NOT release Task A's 2 tools!
        var cancelB = taskB.Cancel("Huy Task B", _now.AddHours(1), [tool]);
        Assert.That(cancelB.IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));

        // Task A cancels -> now releases its own 2 tools
        var cancelA = taskA.Cancel("Huy Task A", _now.AddHours(2), [tool]);
        Assert.That(cancelA.IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(2m));
    }

    [Test]
    public void Failed_Verify_MustNotPartiallyConsume_Material()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 10000m, _now);
        task.AddPlannedResource(material, 20m, _now);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now);
        task.AddPlannedResource(tool, 3m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        // Tool quantity mismatch: returned 1 + damaged 0 + lost 0 = 1 != 3 planned
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, actualQuantityUsed: 20m),
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 1m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyResult.IsFailure, Is.True);
        Assert.That(verifyResult.Error, Is.EqualTo(CareTaskErrors.ToolQuantityMismatch));

        // Verify that material was NOT partially consumed!
        Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(material.ReservedQuantity, Is.EqualTo(20m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(3m));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
    }

    [Test]
    public void Create_SpecificPlants_Requires_TargetZoneId_And_NonEmptyPlants()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        // Missing targetZoneId
        var fail1 = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.SpecificPlants,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: null);
        Assert.That(fail1.IsFailure, Is.True);
        Assert.That(fail1.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));

        // Empty plants
        var fail2 = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.SpecificPlants,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            specificPlants: []);
        Assert.That(fail2.IsFailure, Is.True);
        Assert.That(fail2.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Finding_And_InspectionResult_MismatchedNavigation_MustFailClosed()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var zoneA = Zone.Create(orchardA, "ZA", "Khu A", CreatePolygon(106, 10, 106.1, 10.1));
        var zoneB = Zone.Create(orchardB, "ZB", "Khu B", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        // Cross-orchard zone
        var findingFail = Finding.Create(
            orchardA,
            _today,
            InspectionScope.Zone,
            "Sau benh",
            affectedZoneId: zoneB.Id,
            affectedZone: zoneB);
        Assert.That(findingFail.IsFailure, Is.True);
        Assert.That(findingFail.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));

        var inspectionFail = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            _today,
            targetZoneId: zoneB.Id,
            targetZone: zoneB);
        Assert.That(inspectionFail.IsFailure, Is.True);
        Assert.That(inspectionFail.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));
    }

    [Test]
    public void AddPlannedResource_And_UpdateQuantity_ShouldEmitWarningsAccurately_PerAC01()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // 1. Material with sufficient stock: OnHand = 100, Planned = 30 -> No warning
        var matSufficient = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        matSufficient.RecordStockReceipt(100m, 10000m, _now);
        var res1 = task.AddPlannedResource(matSufficient, 30m, _now);
        Assert.That(res1.IsSuccess, Is.True);
        Assert.That(res1.Value.ShortageWarning, Is.Null);
        Assert.That(res1.Value.Resource.PlannedQuantity, Is.EqualTo(30m));

        // 2. Material with shortage: OnHand = 10, Planned = 25 -> MaterialAvailableQuantity = -15 -> Warning shortage 15
        var matShort = InventoryItem.CreateConsumableMaterial(orchardId, "Thuoc Tru Sau", Guid.NewGuid()).Value;
        matShort.RecordStockReceipt(10m, 20000m, _now);
        var res2 = task.AddPlannedResource(matShort, 25m, _now);
        Assert.That(res2.IsSuccess, Is.True);
        Assert.That(res2.Value.ShortageWarning, Is.Not.Null);
        Assert.That(res2.Value.ShortageWarning!.InventoryItemId, Is.EqualTo(matShort.Id));
        Assert.That(res2.Value.ShortageWarning.ShortageQuantity, Is.EqualTo(15m));

        // 3. Update material quantity to 40m -> MaterialAvailableQuantity = 10 - 40 = -30 -> Warning shortage 30
        var updateMat = task.UpdatePlannedResourceQuantity(matShort, 40m, _now);
        Assert.That(updateMat.IsSuccess, Is.True);
        Assert.That(updateMat.Value.ShortageWarning, Is.Not.Null);
        Assert.That(updateMat.Value.ShortageWarning!.ShortageQuantity, Is.EqualTo(30m));

        // 4. Update material quantity down to 5m -> MaterialAvailableQuantity = 10 - 5 = 5 >= 0 -> No warning
        var updateMatDown = task.UpdatePlannedResourceQuantity(matShort, 5m, _now);
        Assert.That(updateMatDown.IsSuccess, Is.True);
        Assert.That(updateMatDown.Value.ShortageWarning, Is.Null);

        // 5. Tool with sufficient pool: Available = 5, Planned = 3 -> own = 3 -> No warning
        var toolSufficient = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        toolSufficient.RecordToolPurchase(5, 50000m, _now);
        var res3 = task.AddPlannedResource(toolSufficient, 3m, _now);
        Assert.That(res3.IsSuccess, Is.True);
        Assert.That(res3.Value.ShortageWarning, Is.Null);

        // 6. Tool with shortage: Available = 1, Planned = 4 -> own = 1, shortage = 3 -> Warning shortage 3
        var toolShort = InventoryItem.CreateReusableTool(orchardId, "May Bom", Guid.NewGuid()).Value;
        toolShort.RecordToolPurchase(1, 150000m, _now);
        var res4 = task.AddPlannedResource(toolShort, 4m, _now);
        Assert.That(res4.IsSuccess, Is.True);
        Assert.That(res4.Value.ShortageWarning, Is.Not.Null);
        Assert.That(res4.Value.ShortageWarning!.ShortageQuantity, Is.EqualTo(3m));

        // 7. Update tool quantity up to 6m when Available is 0 -> shortage = 6 - 1 = 5 -> Warning shortage 5
        var updateTool = task.UpdatePlannedResourceQuantity(toolShort, 6m, _now);
        Assert.That(updateTool.IsSuccess, Is.True);
        Assert.That(updateTool.Value.ShortageWarning, Is.Not.Null);
        Assert.That(updateTool.Value.ShortageWarning!.ShortageQuantity, Is.EqualTo(5m));
    }

    [Test]
    public void Cancel_Atomicity_WhenSecondResourceFails_MustNotMutateFirstResource()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var mat1 = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        mat1.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(mat1, 10m, _now);

        var mat2 = InventoryItem.CreateConsumableMaterial(orchardId, "Voi bot", Guid.NewGuid()).Value;
        mat2.RecordStockReceipt(50m, 5000m, _now);
        task.AddPlannedResource(mat2, 10m, _now);

        // Provide only mat1 in inventoryItems for Cancel -> mat2 is missing from input!
        var cancelFail = task.Cancel("Huy task", _now.AddHours(1), [mat1]);
        Assert.That(cancelFail.IsFailure, Is.True);
        Assert.That(cancelFail.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));

        // Invariant: mat1 MUST NOT have been released!
        Assert.That(mat1.ReservedQuantity, Is.EqualTo(10m));
        Assert.That(mat2.ReservedQuantity, Is.EqualTo(10m));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
    }

    [Test]
    public void Verify_ToolShortageReconciliation_AllocatesFromAvailable_AndMaintainsOtherTaskReservations()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now); // Available = 5

        var taskA = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        var taskB = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Task A plans 4 tools -> Available becomes 1, Reserved becomes 4 (Task A own = 4)
        taskA.AddPlannedResource(tool, 4m, _now);

        // Task B plans 3 tools -> Available is 1, so Task B reserves 1 (shortage = 2)
        // Global: Available = 0, Reserved = 5 (Task A own 4, Task B own 1)
        taskB.AddPlannedResource(tool, 3m, _now);

        taskB.Start(_now);
        taskB.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Xong");

        // Attempt verify Task B when Available is 0 (< shortage of 2) -> must reject with InsufficientSourcePool!
        var verificationsB = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 2m, damagedQuantity: 1m, lostQuantity: 0m)
        };
        var verifyFail = taskB.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verificationsB);
        Assert.That(verifyFail.IsFailure, Is.True);
        Assert.That(verifyFail.Error, Is.EqualTo(InventoryItemErrors.InsufficientSourcePool));

        // Now purchase 2 more tools into Available pool -> Available = 2
        tool.RecordToolPurchase(2, 50000m, _now.AddHours(3));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(2m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(5m)); // Task A own 4 + Task B own 1

        // Verify Task B now: shortage of 2 is allocated from Available (2 -> 0, Reserved becomes 7)
        // Returned 2 -> Available becomes 2
        // Damaged 1 -> Damaged becomes 1, Reserved becomes 4 (Task A's 4 tools remain reserved!)
        var verifySuccess = taskB.Verify(ownerUserId, ownerUserId, _now.AddHours(4), verificationsB);
        Assert.That(verifySuccess.IsSuccess, Is.True);
        Assert.That(taskB.Status, Is.EqualTo(CareTaskStatus.Verified));

        Assert.That(tool.AvailableQuantity, Is.EqualTo(2m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(4m)); // Task A's 4 reserved tools are UNTOUCHED!
        Assert.That(tool.DamagedQuantity, Is.EqualTo(1m));
    }

    [Test]
    public void CreateRoutine_WhenSeasonIdSuppliedButSeasonNull_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var result = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: null, // ID supplied but related object is null
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void CreateRoutine_WhenStageIdSuppliedButStageNull_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var result = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: null, // ID supplied but stage is null
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void CreateRoutine_WhenExpectedCareIdSuppliedButExpectedCareNull_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var result = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            expectedCareId: Guid.NewGuid(),
            expectedCare: null, // ID supplied but expectedCare is null
            targetZoneId: zone.Id,
            targetZone: zone);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Create_TargetZoneScope_WhenZoneIdSuppliedButZoneNull_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();

        var result = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Zone,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: null); // ID supplied but zone is null

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Create_TargetRowScope_WhenRowIdSuppliedButRowNull_OrRowUpstreamZoneMissing_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var rowLine = CreateLineString(106.0, 10.0, 106.1, 10.1);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hang 1", rowLine);

        // Case A: targetRowId supplied, targetRow is null
        var failNullObject = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Row,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetRowId: row.Id,
            targetRow: null);
        Assert.That(failNullObject.IsFailure, Is.True);
        Assert.That(failNullObject.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));

        // Case B: targetRow supplied, but its Zone navigation is null and targetRowZone is null
        Assert.That(row.Zone, Is.Null);
        var failMissingNavigation = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Row,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetRowId: row.Id,
            targetRow: row,
            targetRowZone: null);
        Assert.That(failMissingNavigation.IsFailure, Is.True);
        Assert.That(failMissingNavigation.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Create_TargetPlantScope_WhenPlantIdSuppliedButPlantNull_OrPlantPositionMissing_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var positionId = Guid.NewGuid();
        var plant = Plant.Create(positionId, Guid.NewGuid(), _today, _today).Value;

        // Case A: targetPlantId supplied, targetPlant is null
        var failNullObject = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Plant,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetPlantId: plant.Id,
            targetPlant: null);
        Assert.That(failNullObject.IsFailure, Is.True);
        Assert.That(failNullObject.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));

        // Case B: targetPlant supplied, but PlantPosition navigation is null
        Assert.That(plant.PlantPosition, Is.Null);
        var failMissingNavigation = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.Plant,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetPlantId: plant.Id,
            targetPlant: plant);
        Assert.That(failMissingNavigation.IsFailure, Is.True);
        Assert.That(failMissingNavigation.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Create_SpecificPlantsScope_WhenTargetZoneNull_OrPlantNavigationMissing_MustFailClosedWithCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var positionId = Guid.NewGuid();
        var plant = Plant.Create(positionId, Guid.NewGuid(), _today, _today).Value;

        // Case A: targetZone is null
        var failNullZone = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.SpecificPlants,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: null,
            specificPlants: [plant]);
        Assert.That(failNullZone.IsFailure, Is.True);
        Assert.That(failNullZone.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));

        // Case B: targetZone is valid, but plant in specificPlants has null PlantPosition
        Assert.That(plant.PlantPosition, Is.Null);
        var failMissingPlantNav = CareTask.Create(
            orchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.SpecificPlants,
            _today.AddDays(1),
            cropSeasonId: season.Id,
            cropSeason: season,
            cropSeasonStageId: stage.Id,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone,
            specificPlants: [plant]);
        Assert.That(failMissingPlantNav.IsFailure, Is.True);
        Assert.That(failMissingPlantNav.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Finding_Create_WhenIdSuppliedButRelatedObjectOrNavigationMissing_MustFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var rowLine = CreateLineString(106.0, 10.0, 106.1, 10.1);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hang 1", rowLine);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _today, _today).Value;

        // 1. Zone scope: affectedZoneId supplied, affectedZone is null
        var failZoneNull = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            "Sau benh",
            affectedZoneId: zone.Id,
            affectedZone: null);
        Assert.That(failZoneNull.IsFailure, Is.True);
        Assert.That(failZoneNull.Error, Is.EqualTo(FindingErrors.InvalidScope));

        // 2. Row scope: affectedRowId supplied, affectedRow is null
        var failRowNull = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            "Sau benh",
            affectedRowId: row.Id,
            affectedRow: null);
        Assert.That(failRowNull.IsFailure, Is.True);
        Assert.That(failRowNull.Error, Is.EqualTo(FindingErrors.InvalidScope));

        // 3. Row scope: affectedRow supplied, but its Zone navigation is null and affectedRowZone is null
        Assert.That(row.Zone, Is.Null);
        var failRowMissingNav = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            "Sau benh",
            affectedRowId: row.Id,
            affectedRow: row,
            affectedRowZone: null);
        Assert.That(failRowMissingNav.IsFailure, Is.True);
        Assert.That(failRowMissingNav.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));

        // 4. Plant scope: affectedPlantId supplied, affectedPlant is null
        var failPlantNull = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            "Sau benh",
            affectedPlantId: plant.Id,
            affectedPlant: null);
        Assert.That(failPlantNull.IsFailure, Is.True);
        Assert.That(failPlantNull.Error, Is.EqualTo(FindingErrors.InvalidScope));

        // 5. Plant scope: affectedPlant supplied, but PlantPosition is null
        Assert.That(plant.PlantPosition, Is.Null);
        var failPlantMissingNav = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            "Sau benh",
            affectedPlantId: plant.Id,
            affectedPlant: plant);
        Assert.That(failPlantMissingNav.IsFailure, Is.True);
        Assert.That(failPlantMissingNav.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));

        // 6. inspectionResultId supplied, but inspectionResult is null
        var failInspectionNull = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            "Sau benh",
            affectedZoneId: zone.Id,
            affectedZone: zone,
            inspectionResultId: Guid.NewGuid(),
            inspectionResult: null);
        Assert.That(failInspectionNull.IsFailure, Is.True);
        Assert.That(failInspectionNull.Error, Is.EqualTo(FindingErrors.InvalidScope));
    }

    [Test]
    public void InspectionResult_Create_WhenIdSuppliedButRelatedObjectOrNavigationMissing_MustFailClosed()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        var rowLine = CreateLineString(106.0, 10.0, 106.1, 10.1);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Hang 1", rowLine);
        var plant = Plant.Create(Guid.NewGuid(), Guid.NewGuid(), _today, _today).Value;

        // 1. Zone scope: targetZoneId supplied, targetZone is null
        var failZoneNull = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            _today,
            targetZoneId: zone.Id,
            targetZone: null);
        Assert.That(failZoneNull.IsFailure, Is.True);
        Assert.That(failZoneNull.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));

        // 2. Row scope: targetRowId supplied, targetRow is null
        var failRowNull = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            InspectionOutcome.NoAbnormality,
            _today,
            targetRowId: row.Id,
            targetRow: null);
        Assert.That(failRowNull.IsFailure, Is.True);
        Assert.That(failRowNull.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));

        // 3. Row scope: targetRow supplied, but Zone navigation is null and targetRowZone is null
        Assert.That(row.Zone, Is.Null);
        var failRowMissingNav = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Row,
            InspectionOutcome.NoAbnormality,
            _today,
            targetRowId: row.Id,
            targetRow: row,
            targetRowZone: null);
        Assert.That(failRowMissingNav.IsFailure, Is.True);
        Assert.That(failRowMissingNav.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));

        // 4. Plant scope: targetPlantId supplied, targetPlant is null
        var failPlantNull = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.NoAbnormality,
            _today,
            targetPlantId: plant.Id,
            targetPlant: null);
        Assert.That(failPlantNull.IsFailure, Is.True);
        Assert.That(failPlantNull.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));

        // 5. Plant scope: targetPlant supplied, but PlantPosition navigation is null
        Assert.That(plant.PlantPosition, Is.Null);
        var failPlantMissingNav = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Plant,
            InspectionOutcome.NoAbnormality,
            _today,
            targetPlantId: plant.Id,
            targetPlant: plant);
        Assert.That(failPlantMissingNav.IsFailure, Is.True);
        Assert.That(failPlantMissingNav.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));

        // 6. plannedCareActionId supplied, plannedCareAction is null
        var failCareActionNull = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            _today,
            targetZoneId: zone.Id,
            targetZone: zone,
            plannedCareActionId: Guid.NewGuid(),
            plannedCareAction: null);
        Assert.That(failCareActionNull.IsFailure, Is.True);
        Assert.That(failCareActionNull.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));
    }

    [Test]
    public void Verify_WhenToolQuantityHasFractionalPart_MustFailWithInvalidResourceQuantity_AndPreserveState()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo cat canh", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now); // Available = 5, Reserved = 0

        var addRes = task.AddPlannedResource(tool, 1m, _now);
        Assert.That(addRes.IsSuccess, Is.True);
        // Tool pool state: Available = 4, Reserved = 1 (task own = 1)
        Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(1m));

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Cat tia xong");
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        // 466n counterexample: planned = 1, returned = 0, damaged = 0.5, lost = 0.5
        // Sum returned(0) + damaged(0.5) + lost(0.5) = 1.0 (equals planned!), but quantities are fractional!
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 0m, damagedQuantity: 0.5m, lostQuantity: 0.5m)
        };

        var toolMovementsBefore = SnapshotMovements(tool);
        Assert.That(toolMovementsBefore, Has.Count.EqualTo(2)); // Purchase + Initial reservation

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyResult.IsFailure, Is.True);
        Assert.That(verifyResult.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));

        // Full state immutability assertion
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(1m));
        Assert.That(tool.DamagedQuantity, Is.EqualTo(0m));
        Assert.That(tool.LostQuantity, Is.EqualTo(0m));

        var resource = task.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(resource.ReservedQuantity, Is.EqualTo(1m));
        Assert.That(resource.ReturnedQuantity, Is.Null);
        Assert.That(resource.DamagedQuantity, Is.Null);
        Assert.That(resource.LostQuantity, Is.Null);

        // Movement immutability: failure must not add, remove or modify any movement
        var toolMovementsAfter = SnapshotMovements(tool);
        Assert.That(toolMovementsAfter, Is.EqualTo(toolMovementsBefore));
        Assert.That(tool.Movements.Any(m => m.ToToolStatus == ToolStatus.Damaged || m.ToToolStatus == ToolStatus.Lost), Is.False);
        Assert.That(tool.Movements.Any(m => m.FromToolStatus == ToolStatus.Reserved && m.ToToolStatus == ToolStatus.Available), Is.False);
    }

    [Test]
    public void Verify_WhenMaterialReservationDepletedExternally_MustFailWithInsufficientMaterialReservation_AndPreserveState()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 10000m, _now);

        var addRes = task.AddPlannedResource(material, 10m, _now);
        Assert.That(addRes.IsSuccess, Is.True);
        Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Bon phan xong");
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        // 466n counterexample: Material task holds 10m own reservation,
        // but global pool ReservedQuantity was released/depleted externally prior to Verify!
        var externalReleaseResult = material.ReleaseMaterial(10m);
        Assert.That(externalReleaseResult.IsSuccess, Is.True);
        Assert.That(material.ReservedQuantity, Is.EqualTo(0m));

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, actualQuantityUsed: 10m)
        };

        var materialMovementsBefore = SnapshotMovements(material);
        Assert.That(materialMovementsBefore, Has.Count.EqualTo(1)); // Receipt

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyResult.IsFailure, Is.True);
        Assert.That(verifyResult.Error, Is.EqualTo(CareTaskErrors.InsufficientMaterialReservation));

        // Full state immutability assertion
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(material.OnHandQuantity, Is.EqualTo(100m)); // OnHand NOT consumed!
        Assert.That(material.ReservedQuantity, Is.EqualTo(0m));

        var resource = task.Resources.Single(r => r.InventoryItemId == material.Id);
        Assert.That(resource.ReservedQuantity, Is.EqualTo(10m)); // Task's own reservation NOT cleared
        Assert.That(resource.ActualQuantityUsed, Is.Null);

        // Movement immutability: failure must not add any consumption movement
        var materialMovementsAfter = SnapshotMovements(material);
        Assert.That(materialMovementsAfter, Is.EqualTo(materialMovementsBefore));
        Assert.That(material.Movements.Any(m => m.MovementType == MovementType.Consumption), Is.False);
    }

    [Test]
    public void Verify_MultiResource_WhenLastResourceFailsPool_MustNotPartiallyMutateEarlierResources()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Resource 1: Material
        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 10000m, _now);
        task.AddPlannedResource(material, 20m, _now); // OnHand 100, Reserved 20, own 20

        // Resource 2: Tool with shortage
        var tool = InventoryItem.CreateReusableTool(orchardId, "May Bom", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(2, 50000m, _now); // Available = 2
        task.AddPlannedResource(tool, 3m, _now); // Planned 3, own 2, shortage = 1, Available = 0

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Hoan thanh");

        // Verify inputs: Material is valid (actual = 20), Tool returned 3 (requires 1 from Available, but Available is 0!)
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, actualQuantityUsed: 20m),
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 3m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var materialMovementsBefore = SnapshotMovements(material);
        Assert.That(materialMovementsBefore, Has.Count.EqualTo(1)); // Receipt
        var toolMovementsBefore = SnapshotMovements(tool);
        Assert.That(toolMovementsBefore, Has.Count.EqualTo(2)); // Purchase + Reservation

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyResult.IsFailure, Is.True);
        Assert.That(verifyResult.Error, Is.EqualTo(InventoryItemErrors.InsufficientSourcePool));

        // Full immutability: Earlier resource (Material) was NOT partially consumed or released!
        Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(material.ReservedQuantity, Is.EqualTo(20m));
        var matResource = task.Resources.Single(r => r.InventoryItemId == material.Id);
        Assert.That(matResource.ReservedQuantity, Is.EqualTo(20m));
        Assert.That(matResource.ActualQuantityUsed, Is.Null);

        // Tool state untouched
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
        var toolResource = task.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(toolResource.ReservedQuantity, Is.EqualTo(2m));
        Assert.That(toolResource.ReturnedQuantity, Is.Null);

        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        // Movement immutability for BOTH resources
        var materialMovementsAfter = SnapshotMovements(material);
        Assert.That(materialMovementsAfter, Is.EqualTo(materialMovementsBefore));
        Assert.That(material.Movements.Any(m => m.MovementType == MovementType.Consumption), Is.False);

        var toolMovementsAfter = SnapshotMovements(tool);
        Assert.That(toolMovementsAfter, Is.EqualTo(toolMovementsBefore));
        Assert.That(tool.Movements.Any(m => m.FromToolStatus == ToolStatus.Reserved && m.ToToolStatus == ToolStatus.Available), Is.False);
        Assert.That(tool.Movements.Any(m => m.ToToolStatus == ToolStatus.Damaged || m.ToToolStatus == ToolStatus.Lost), Is.False);
    }

    [Test]
    public void Cancel_MultiResource_WhenLastResourceFailsValidation_MustNotPartiallyReleaseEarlierResources()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Resource 1: Material 1
        var mat1 = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        mat1.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(mat1, 10m, _now); // Reserved = 10, own = 10

        // Resource 2: Material 2
        var mat2 = InventoryItem.CreateConsumableMaterial(orchardId, "Voi bot", Guid.NewGuid()).Value;
        mat2.RecordStockReceipt(50m, 5000m, _now);
        task.AddPlannedResource(mat2, 10m, _now); // Reserved = 10, own = 10

        // Deplete mat2 global reservation pool externally so Validate fails
        mat2.ReleaseMaterial(10m);
        Assert.That(mat2.ReservedQuantity, Is.EqualTo(0m));

        var mat1MovementsBefore = SnapshotMovements(mat1);
        Assert.That(mat1MovementsBefore, Has.Count.EqualTo(1)); // Receipt
        var mat2MovementsBefore = SnapshotMovements(mat2);
        Assert.That(mat2MovementsBefore, Has.Count.EqualTo(1)); // Receipt

        var cancelResult = task.Cancel("Huy task", _now.AddHours(1), [mat1, mat2]);
        Assert.That(cancelResult.IsFailure, Is.True);
        Assert.That(cancelResult.Error, Is.EqualTo(CareTaskErrors.InsufficientMaterialReservation));

        // All-or-nothing: mat1 MUST NOT have been released!
        Assert.That(mat1.ReservedQuantity, Is.EqualTo(10m));
        var res1 = task.Resources.Single(r => r.InventoryItemId == mat1.Id);
        Assert.That(res1.ReservedQuantity, Is.EqualTo(10m));

        Assert.That(mat2.ReservedQuantity, Is.EqualTo(0m));
        var res2 = task.Resources.Single(r => r.InventoryItemId == mat2.Id);
        Assert.That(res2.ReservedQuantity, Is.EqualTo(10m));

        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));

        // Movement immutability for BOTH resources
        var mat1MovementsAfter = SnapshotMovements(mat1);
        Assert.That(mat1MovementsAfter, Is.EqualTo(mat1MovementsBefore));
        var mat2MovementsAfter = SnapshotMovements(mat2);
        Assert.That(mat2MovementsAfter, Is.EqualTo(mat2MovementsBefore));
    }

    [Test]
    public void Verify_ValidZeroCalls_ReleasesReservationWithoutDeductingOnHand_AndHandlesZeroDamageLoss()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Material with actualQuantityUsed = 0m
        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        // Tool with returnedQuantity = 2m, damagedQuantity = 0m, lostQuantity = 0m
        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now); // Available = 5
        task.AddPlannedResource(tool, 2m, _now); // Available = 3, Reserved = 2

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Hoan thanh khong dung vat tu");

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, actualQuantityUsed: 0m),
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: 2m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var verifyResult = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));

        // Material: reservation released (10 -> 0), but OnHand NOT deducted (remains 100m)
        Assert.That(material.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
        var matResource = task.Resources.Single(r => r.InventoryItemId == material.Id);
        Assert.That(matResource.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(matResource.ActualQuantityUsed, Is.EqualTo(0m));

        // Tool: returned to Available (3 + 2 = 5), Reserved = 0, Damaged = 0, Lost = 0
        Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(tool.DamagedQuantity, Is.EqualTo(0m));
        Assert.That(tool.LostQuantity, Is.EqualTo(0m));
        var toolResource = task.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(toolResource.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(toolResource.ReturnedQuantity, Is.EqualTo(2m));
        Assert.That(toolResource.DamagedQuantity, Is.EqualTo(0m));
        Assert.That(toolResource.LostQuantity, Is.EqualTo(0m));

        // Movement verification:
        // Material: actualQuantityUsed = 0m must NOT create any Consumption movement
        Assert.That(material.Movements.Count, Is.EqualTo(1));
        Assert.That(material.Movements.Single().MovementType, Is.EqualTo(MovementType.Receipt));
        Assert.That(material.Movements.Any(m => m.MovementType == MovementType.Consumption), Is.False);

        // Tool: returned = 2m creates exactly 1 return movement (Reserved -> Available);
        // damaged = 0m and lost = 0m must NOT create any status transition movement; no 0-quantity movements
        Assert.That(tool.Movements.Count, Is.EqualTo(3)); // Purchase(5) + Reservation(2) + Return(2)
        var returnMovements = tool.Movements.Where(m => m.FromToolStatus == ToolStatus.Reserved && m.ToToolStatus == ToolStatus.Available).ToList();
        Assert.That(returnMovements, Has.Count.EqualTo(1));
        Assert.That(returnMovements[0].Quantity, Is.EqualTo(2m));
        Assert.That(tool.Movements.Any(m => m.ToToolStatus == ToolStatus.Damaged), Is.False);
        Assert.That(tool.Movements.Any(m => m.ToToolStatus == ToolStatus.Lost), Is.False);
        Assert.That(tool.Movements.Any(m => m.Quantity <= 0m), Is.False);
    }

    [Test]
    public void TaskResource_QuantityExceedingInt32MaxValue_ChunksTransfersWithoutOverflow_OnAddAndCancelAndVerify()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();

        var tool = InventoryItem.CreateReusableTool(orchardId, "Bao bi chuyen dung", Guid.NewGuid()).Value;
        // Purchase int.MaxValue + 5 tools
        var purchase1 = tool.RecordToolPurchase(int.MaxValue, 100m, _now);
        Assert.That(purchase1.IsSuccess, Is.True);
        var purchase2 = tool.RecordToolPurchase(5, 100m, _now);
        Assert.That(purchase2.IsSuccess, Is.True);

        decimal largeQuantity = (decimal)int.MaxValue + 5m;
        Assert.That(tool.AvailableQuantity, Is.EqualTo(largeQuantity));

        // 1. AddPlannedResource with largeQuantity chunks via MoveTool
        var taskA = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        var addRes = taskA.AddPlannedResource(tool, largeQuantity, _now);
        Assert.That(addRes.IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(largeQuantity));
        var resA = taskA.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(resA.ReservedQuantity, Is.EqualTo(largeQuantity));

        var addMovementsA = tool.Movements.Where(m => m.FromToolStatus == ToolStatus.Available && m.ToToolStatus == ToolStatus.Reserved).ToList();
        Assert.That(addMovementsA, Has.Count.EqualTo(2));
        Assert.That(addMovementsA[0].Quantity, Is.EqualTo((decimal)int.MaxValue));
        Assert.That(addMovementsA[1].Quantity, Is.EqualTo(5m));
        Assert.That(addMovementsA.Sum(m => m.Quantity), Is.EqualTo(largeQuantity));

        // 2. Cancel releases largeQuantity in chunks without overflow
        var cancelRes = taskA.Cancel("Huy task so luong lon", _now.AddHours(1), [tool]);
        Assert.That(cancelRes.IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(largeQuantity));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(resA.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(taskA.Status, Is.EqualTo(CareTaskStatus.Cancelled));

        var cancelMovementsA = tool.Movements.Where(m => m.FromToolStatus == ToolStatus.Reserved && m.ToToolStatus == ToolStatus.Available).ToList();
        Assert.That(cancelMovementsA, Has.Count.EqualTo(2));
        Assert.That(cancelMovementsA[0].Quantity, Is.EqualTo((decimal)int.MaxValue));
        Assert.That(cancelMovementsA[1].Quantity, Is.EqualTo(5m));
        Assert.That(cancelMovementsA.Sum(m => m.Quantity), Is.EqualTo(largeQuantity));

        // 3. Add to Task B, complete and Verify largeQuantity in chunks
        var taskB = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        var addResB = taskB.AddPlannedResource(tool, largeQuantity, _now);
        Assert.That(addResB.IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(largeQuantity));

        var allAddMovements = tool.Movements.Where(m => m.FromToolStatus == ToolStatus.Available && m.ToToolStatus == ToolStatus.Reserved).ToList();
        Assert.That(allAddMovements, Has.Count.EqualTo(4));
        var addMovementsB = allAddMovements.Skip(2).ToList();
        Assert.That(addMovementsB[0].Quantity, Is.EqualTo((decimal)int.MaxValue));
        Assert.That(addMovementsB[1].Quantity, Is.EqualTo(5m));
        Assert.That(addMovementsB.Sum(m => m.Quantity), Is.EqualTo(largeQuantity));

        taskB.Start(_now);
        taskB.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Xong task lon");

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: largeQuantity, damagedQuantity: 0m, lostQuantity: 0m)
        };
        var verifyRes = taskB.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(verifyRes.IsSuccess, Is.True);
        Assert.That(taskB.Status, Is.EqualTo(CareTaskStatus.Verified));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(largeQuantity));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
        var resB = taskB.Resources.Single(r => r.InventoryItemId == tool.Id);
        Assert.That(resB.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(resB.ReturnedQuantity, Is.EqualTo(largeQuantity));

        var allReturnMovements = tool.Movements.Where(m => m.FromToolStatus == ToolStatus.Reserved && m.ToToolStatus == ToolStatus.Available).ToList();
        Assert.That(allReturnMovements, Has.Count.EqualTo(4));
        var verifyMovementsB = allReturnMovements.Skip(2).ToList();
        Assert.That(verifyMovementsB[0].Quantity, Is.EqualTo((decimal)int.MaxValue));
        Assert.That(verifyMovementsB[1].Quantity, Is.EqualTo(5m));
        Assert.That(verifyMovementsB.Sum(m => m.Quantity), Is.EqualTo(largeQuantity));

        // Global tool movement invariants: 2 purchases + 2 addA + 2 cancelA + 2 addB + 2 verifyB = 10 movements
        Assert.That(tool.Movements.Count, Is.EqualTo(10));
        Assert.That(tool.Movements.Any(m => m.Quantity <= 0m), Is.False);
        Assert.That(tool.Movements.Any(m => m.ToToolStatus == ToolStatus.Damaged || m.ToToolStatus == ToolStatus.Lost), Is.False);
    }

    [Test]
    public void Reschedule_StatusNotScheduled_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);

        var result = task.Reschedule(_today.AddDays(5), _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));
    }

    [Test]
    public void Reschedule_PastExecutionDate_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var result = task.Reschedule(_today.AddDays(-1), _today);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.PastExecutionDateNotAllowed));
    }

    [Test]
    public void Reschedule_ValidDate_ShouldSucceed()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var newDate = _today.AddDays(5);
        var result = task.Reschedule(newDate, _today);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.ExecutionDate, Is.EqualTo(newDate));
    }

    [Test]
    public void UpdateDetails_StatusNotScheduled_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);

        var result = task.UpdateDetails("Huong dan", "Ghi chu", CareTaskExecutionMethod.Worker);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));
    }

    [Test]
    public void UpdateDetails_ValidParameters_ShouldSucceed()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var result = task.UpdateDetails("  Chi dan ky thuat  ", "  Ghi chu moi  ", CareTaskExecutionMethod.Worker);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(task.WorkInstructions, Is.EqualTo("Chi dan ky thuat"));
            Assert.That(task.Notes, Is.EqualTo("Ghi chu moi"));
            Assert.That(task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
        });
    }

    [Test]
    public void UpdateNotes_WhenStatusCancelled_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Cancel("Huy cong viec", _now, null);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Cancelled));

        var result = task.UpdateNotes("Ghi chu bi sua sau khi huy");
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
    }

    [Test]
    public void UpdateNotes_WhenScheduled_ShouldSucceed()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var result = task.UpdateNotes("  Ghi chu cap nhat hop le  ");
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(task.Notes, Is.EqualTo("Ghi chu cap nhat hop le"));
    }

    [Test]
    public void ActivateInvitation_InvalidStatusOrExecutionMethod_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        // Personal execution method
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Personal);

        var failMethod = task.ActivateInvitation("hash_abc", "token_abc");
        Assert.That(failMethod.IsFailure, Is.True);
        Assert.That(failMethod.Error, Is.EqualTo(CareTaskErrors.InvitationNotAllowed));

        // Status Completed with Worker method
        var workerTask = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        workerTask.Start(_now);
        workerTask.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var failStatus = workerTask.ActivateInvitation("hash_abc", "token_abc");
        Assert.That(failStatus.IsFailure, Is.True);
        Assert.That(failStatus.Error, Is.EqualTo(CareTaskErrors.InvitationNotAllowed));
    }

    [Test]
    public void ActivateInvitation_EmptyToken_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);

        var failHash = task.ActivateInvitation("   ", "token_abc");
        Assert.That(failHash.IsFailure, Is.True);
        Assert.That(failHash.Error, Is.EqualTo(CareTaskErrors.InvitationInvalid));

        var failToken = task.ActivateInvitation("hash_abc", "   ");
        Assert.That(failToken.IsFailure, Is.True);
        Assert.That(failToken.Error, Is.EqualTo(CareTaskErrors.InvitationInvalid));
    }

    [Test]
    public void JoinWorker_InvalidStatus_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        task.Cancel("Huy", _now, null);
        var worker = Worker.Create(orchardId, "Nguyen Van B", "0912345679", _now).Value;

        var result = task.JoinWorker(worker, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
    }

    [Test]
    public void JoinWorker_CrossOrchardWorker_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        task.ActivateInvitation("hash_abc", "token_abc");

        var foreignWorker = Worker.Create(Guid.NewGuid(), "Nguyen Van Foreign", "0912345680", _now).Value;

        var result = task.JoinWorker(foreignWorker, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void JoinWorker_DuplicateWorker_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage, executionMethod: CareTaskExecutionMethod.Worker);
        task.ActivateInvitation("hash_abc", "token_abc");

        var worker = Worker.Create(orchardId, "Nguyen Van C", "0912345681", _now).Value;

        var firstJoin = task.JoinWorker(worker, _now);
        Assert.That(firstJoin.IsSuccess, Is.True);

        var duplicateJoin = task.JoinWorker(worker, _now);
        Assert.That(duplicateJoin.IsFailure, Is.True);
        Assert.That(duplicateJoin.Error, Is.EqualTo(CareTaskErrors.DuplicateAssignment));
    }

    [Test]
    public void RequestRework_NotOwner_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var foreignUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var result = task.RequestRework(foreignUserId, ownerUserId, "Lam lai", _now.AddHours(3));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.OnlyOwnerCanVerify));
    }

    [Test]
    public void RequestRework_StatusNotCompleted_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        // Status is Scheduled, not Completed

        var result = task.RequestRework(ownerUserId, ownerUserId, "Lam lai", _now.AddHours(3));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
    }

    [Test]
    public void RequestRework_EmptyReason_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var result = task.RequestRework(ownerUserId, ownerUserId, "   ", _now.AddHours(3));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.ReworkReasonRequired));
    }

    [Test]
    public void Verify_StatusNotCompleted_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        // Status is Scheduled

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3));
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
    }

    [Test]
    public void Verify_NegativeLaborCost_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), totalLaborCost: -50000m);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
    }

    [Test]
    public void Verify_NullResourceVerificationsWhenResourcesPlanned_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        // Pass null resourceVerifications while task has 1 resource
        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), resourceVerifications: null);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
    }

    [Test]
    public void Verify_CrossOrchardOrNullInventoryItemInVerification_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var foreignMaterial = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan ngoai", Guid.NewGuid()).Value;

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(foreignMaterial, 10m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Verify_DuplicateInventoryItemInVerifications_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        var material2 = InventoryItem.CreateConsumableMaterial(orchardId, "Voi bot", Guid.NewGuid()).Value;
        material2.RecordStockReceipt(50m, 5000m, _now);
        task.AddPlannedResource(material2, 5m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        // Duplicate material in 2 verification inputs
        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForMaterial(material, 10m),
            TaskResourceVerificationInput.ForMaterial(material, 5m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DuplicateAssignment));
    }

    [Test]
    public void Verify_NegativeToolQuantities_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var ownerUserId = Guid.NewGuid();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var tool = InventoryItem.CreateReusableTool(orchardId, "Keo", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 50000m, _now);
        task.AddPlannedResource(tool, 2m, _now);

        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");

        var verifications = new List<TaskResourceVerificationInput>
        {
            TaskResourceVerificationInput.ForTool(tool, returnedQuantity: -1m, damagedQuantity: 0m, lostQuantity: 0m)
        };

        var result = task.Verify(ownerUserId, ownerUserId, _now.AddHours(3), verifications);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
    }

    [Test]
    public void Cancel_InvalidStatus_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);
        task.Start(_now);
        task.ReportCompletion(_now.AddHours(2), [Guid.NewGuid()], "Done");
        // Status is Completed

        var result = task.Cancel("Huy sau khi xong", _now.AddHours(3), null);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
    }

    [Test]
    public void Cancel_EmptyCancellationReason_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var result = task.Cancel("   ", _now, null);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CancellationReasonRequired));
    }

    [Test]
    public void Cancel_CrossOrchardInventoryItem_ShouldFail()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var foreignItem = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Vat tu ngoai", Guid.NewGuid()).Value;

        var result = task.Cancel("Huy do troi mua", _now, [foreignItem]);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
    }

    [Test]
    public void Cancel_DuplicateInventoryItem_ShouldFailDuplicateAssignment()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;

        var result = task.Cancel("Huy do troi mua", _now, [item, item]);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DuplicateAssignment));
    }

    [Test]
    public void AddPlannedResource_WithCrossOrchardInventoryItem_ShouldReturnCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        // Case A: null inventory item
        var nullResult = task.AddPlannedResource(null!, 10m, _now);
        Assert.That(nullResult.IsFailure, Is.True);
        Assert.That(nullResult.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));

        // Case B: foreign orchard item
        var foreignItem = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Vat tu ngoai", Guid.NewGuid()).Value;
        var foreignResult = task.AddPlannedResource(foreignItem, 10m, _now);
        Assert.That(foreignResult.IsFailure, Is.True);
        Assert.That(foreignResult.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
        Assert.That(task.Resources, Is.Empty);
    }

    [Test]
    public void AddPlannedResource_WithDuplicateInventoryItem_ShouldReturnDuplicateAssignment()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        item.RecordStockReceipt(50m, 10000m, _now);

        var firstAdd = task.AddPlannedResource(item, 5m, _now);
        Assert.That(firstAdd.IsSuccess, Is.True);

        var dupAdd = task.AddPlannedResource(item, 5m, _now);
        Assert.That(dupAdd.IsFailure, Is.True);
        Assert.That(dupAdd.Error, Is.EqualTo(CareTaskErrors.DuplicateAssignment));
        Assert.That(task.Resources, Has.Count.EqualTo(1));
    }

    [Test]
    public void UpdatePlannedResourceQuantity_TaskNotInDraftOrScheduled_ShouldReturnInvalidStatus()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        item.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(item, 5m, _now);

        task.Start(_now);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));

        var result = task.UpdatePlannedResourceQuantity(item, 10m, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void UpdatePlannedResourceQuantity_ZeroOrNegativeQuantity_ShouldReturnValidation(decimal invalidQuantity)
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        item.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(item, 5m, _now);

        var result = task.UpdatePlannedResourceQuantity(item, invalidQuantity, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity));
    }

    [Test]
    public void RemovePlannedResource_WithCrossOrchardInventoryItem_ShouldReturnCrossOrchardTarget()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        item.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(item, 5m, _now);

        var foreignItem = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Vat tu ngoai", Guid.NewGuid()).Value;
        var foreignResult = task.RemovePlannedResource(foreignItem, _now);
        Assert.That(foreignResult.IsFailure, Is.True);
        Assert.That(foreignResult.Error, Is.EqualTo(CareTaskErrors.CrossOrchardTarget));
        Assert.That(task.Resources, Has.Count.EqualTo(1));
    }

    [Test]
    public void RemovePlannedResource_ValidResource_ShouldReleaseReservationAndRemove()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var material = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(50m, 10000m, _now);
        task.AddPlannedResource(material, 10m, _now);

        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));
        Assert.That(task.Resources, Has.Count.EqualTo(1));

        var removeResult = task.RemovePlannedResource(material, _now);
        Assert.That(removeResult.IsSuccess, Is.True);

        Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(task.Resources, Is.Empty);
    }

    [Test]
    public void RemovePlannedResource_TaskNotInDraftOrScheduled_ShouldReturnDetailsLockedAfterStart()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var item = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        var receiptResult = item.RecordStockReceipt(50m, 10000m, _now);
        Assert.That(receiptResult.IsSuccess, Is.True);

        var addResult = task.AddPlannedResource(item, 5m, _now);
        Assert.That(addResult.IsSuccess, Is.True);

        var startResult = task.Start(_now);
        Assert.That(startResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));

        var assigned = task.Resources.Single();
        Assert.That(assigned.InventoryItemId, Is.EqualTo(item.Id));
        Assert.That(assigned.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(assigned.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(item.ReservedQuantity, Is.EqualTo(5m));

        var result = task.RemovePlannedResource(item, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart));
        Assert.That(task.Resources, Has.Count.EqualTo(1));

        var postResource = task.Resources.Single();
        Assert.That(postResource.Id, Is.EqualTo(assigned.Id));
        Assert.That(postResource.InventoryItemId, Is.EqualTo(item.Id));
        Assert.That(postResource.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(postResource.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(item.ReservedQuantity, Is.EqualTo(5m));
    }

    [Test]
    public void RemovePlannedResource_UnassignedItemFromSameOrchard_ShouldReturnNotFound()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var assignedItem = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        var receiptResult = assignedItem.RecordStockReceipt(50m, 10000m, _now);
        Assert.That(receiptResult.IsSuccess, Is.True);

        var addResult = task.AddPlannedResource(assignedItem, 5m, _now);
        Assert.That(addResult.IsSuccess, Is.True);

        var unassignedItem = InventoryItem.CreateConsumableMaterial(orchardId, "Phan Kali", Guid.NewGuid()).Value;
        var unassignedReceiptResult = unassignedItem.RecordStockReceipt(50m, 10000m, _now);
        Assert.That(unassignedReceiptResult.IsSuccess, Is.True);

        var assigned = task.Resources.Single();
        Assert.That(assigned.InventoryItemId, Is.EqualTo(assignedItem.Id));
        Assert.That(assigned.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(assigned.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(assignedItem.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(unassignedItem.ReservedQuantity, Is.EqualTo(0m));

        var result = task.RemovePlannedResource(unassignedItem, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(task.Id)));
        Assert.That(task.Resources, Has.Count.EqualTo(1));

        var postResource = task.Resources.Single();
        Assert.That(postResource.Id, Is.EqualTo(assigned.Id));
        Assert.That(postResource.InventoryItemId, Is.EqualTo(assignedItem.Id));
        Assert.That(postResource.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(postResource.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(assignedItem.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(unassignedItem.ReservedQuantity, Is.EqualTo(0m));
    }

    [Test]
    public void UpdatePlannedResourceQuantity_UnassignedItemFromSameOrchard_ShouldReturnNotFound()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var assignedItem = InventoryItem.CreateConsumableMaterial(orchardId, "Phan NPK", Guid.NewGuid()).Value;
        var receiptResult = assignedItem.RecordStockReceipt(50m, 10000m, _now);
        Assert.That(receiptResult.IsSuccess, Is.True);

        var addResult = task.AddPlannedResource(assignedItem, 5m, _now);
        Assert.That(addResult.IsSuccess, Is.True);

        var unassignedItem = InventoryItem.CreateConsumableMaterial(orchardId, "Phan Kali", Guid.NewGuid()).Value;
        var unassignedReceiptResult = unassignedItem.RecordStockReceipt(50m, 10000m, _now);
        Assert.That(unassignedReceiptResult.IsSuccess, Is.True);

        var assigned = task.Resources.Single();
        Assert.That(assigned.InventoryItemId, Is.EqualTo(assignedItem.Id));
        Assert.That(assigned.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(assigned.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(assignedItem.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(unassignedItem.ReservedQuantity, Is.EqualTo(0m));

        var result = task.UpdatePlannedResourceQuantity(unassignedItem, 10m, _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(task.Id)));
        Assert.That(task.Resources, Has.Count.EqualTo(1));

        var postResource = task.Resources.Single();
        Assert.That(postResource.Id, Is.EqualTo(assigned.Id));
        Assert.That(postResource.InventoryItemId, Is.EqualTo(assignedItem.Id));
        Assert.That(postResource.PlannedQuantity, Is.EqualTo(5m));
        Assert.That(postResource.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(assignedItem.ReservedQuantity, Is.EqualTo(5m));
        Assert.That(unassignedItem.ReservedQuantity, Is.EqualTo(0m));
    }

    [Test]
    public void Start_WhenAlreadyStarted_ShouldReturnInvalidStatusTransitionAndPreserveStartedAt()
    {
        var (orchardId, zone, season, stage) = CreateValidRoutineContext();
        var task = CreateValidRoutineCareTask(orchardId, zone, season, stage);

        var firstStart = task.Start(_now);
        Assert.That(firstStart.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
        Assert.That(task.StartedAt, Is.EqualTo(_now));

        var secondStart = task.Start(_now.AddMinutes(10));
        Assert.That(secondStart.IsFailure, Is.True);
        Assert.That(secondStart.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
        Assert.That(task.StartedAt, Is.EqualTo(_now));
    }
}

