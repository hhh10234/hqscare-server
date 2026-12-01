using HQSCare.Application.Features.CareTasks.Commands.VerifyCareTask;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks.Commands;

[TestFixture]
public class VerifyCareTaskCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 20);
    private static readonly DateTimeOffset _now = new(2026, 11, 20, 10, 0, 0, TimeSpan.FromHours(7));
    private static readonly byte[] InitialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string InitialRowVersionBase64 = RowVersionHelper.ToBase64(InitialRowVersion);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeInventoryItemRepository _inventoryRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;

    private Guid _ownerId;
    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private CropSeason _season = null!;
    private CropSeasonStage _stage = null!;
    private CareTask _task = null!;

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

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");

        _careTaskRepo = new FakeCareTaskRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _inventoryRepo = new FakeInventoryItemRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("VO-01", "Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Z01", "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(_orchard.Id, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;

        var seasonResult = CropSeason.Create(
            _zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: baseline,
            zone: _zone);
        _season = seasonResult.Value;
        _stage = _season.AddStage(sStage.Id, 10, "Giai đoạn 1", _today.AddDays(30)).Value;

        _task = CreateCareTaskWithStatusCompleted();
        _careTaskRepo.Tasks.Add(_task);
    }

    private CareTask CreateCareTaskWithStatusCompleted(int? cycleIntervalDays = null)
    {
        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes",
            cycleIntervalDays: cycleIntervalDays);

        var task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        task.Start(_now.AddHours(-3));
        task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Finished successfully");

        return task;
    }

    private VerifyCareTaskCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _inventoryRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    [Test]
    public async Task Handle_WhenToolReconciliationQuantitiesDoNotMatchPlanned_ShouldReturnToolQuantityMismatch()
    {
        // UT-EXV-024: Task in Completed status with planned tool (Planned = 5).
        // Input: Returned = 3, Damaged = 1, Lost = 0 (Total = 4 != 5).
        // Returns Result.Failure with CareTask.ToolQuantityMismatch (400 Bad Request per GBR-90, SPEC §3.1 ACT-05, ERR-08).
        var toolResult = InventoryItem.CreateReusableTool(_orchard.Id, "Kéo cắt cành", Guid.NewGuid());
        Assert.That(toolResult.IsSuccess, Is.True);
        var tool = toolResult.Value;
        var purchaseResult = tool.RecordToolPurchase(10, 100000m, _now.AddDays(-10));
        Assert.That(purchaseResult.IsSuccess, Is.True);
        _inventoryRepo.Items.Add(tool);

        // Natural lifecycle per R1-02: Scheduled -> AddPlannedResource -> Start -> ReportCompletion
        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        var planResult = task.AddPlannedResource(tool, 5m, _now.AddHours(-5));
        Assert.That(planResult.IsSuccess, Is.True);
        Assert.That(task.Resources.Single(r => r.InventoryItemId == tool.Id).ReservedQuantity, Is.EqualTo(5m));

        var startResult = task.Start(_now.AddHours(-3));
        Assert.That(startResult.IsSuccess, Is.True);

        var reportResult = task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Finished successfully");
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        _careTaskRepo.Tasks.Add(task);

        var resourceInputs = new List<ResourceVerificationItemDto>
        {
            new(tool.Id, ActualQuantityUsed: null, ReturnedQuantity: 3m, DamagedQuantity: 1m, LostQuantity: 0m) // 3 + 1 + 0 = 4 != 5
        };

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            resourceInputs,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.ToolQuantityMismatch.Code));
    }

    [Test]
    public async Task Handle_WhenToolReconciliationMatchesPlanned_ShouldVerifyTaskAndReleaseReservation()
    {
        // UT-EXV-025: Task in Completed status with planned tool (Planned = 5).
        // Input: Returned = 4, Damaged = 1, Lost = 0 (Total = 5).
        // Returns Result.Success; status becomes Verified; tools updated; reservation released.
        var toolResult = InventoryItem.CreateReusableTool(_orchard.Id, "Kéo cắt cành", Guid.NewGuid());
        Assert.That(toolResult.IsSuccess, Is.True);
        var tool = toolResult.Value;
        var purchaseResult = tool.RecordToolPurchase(10, 100000m, _now.AddDays(-10));
        Assert.That(purchaseResult.IsSuccess, Is.True);
        _inventoryRepo.Items.Add(tool);

        // Natural lifecycle per R1-02: Scheduled -> AddPlannedResource -> Start -> ReportCompletion
        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        var planResult = task.AddPlannedResource(tool, 5m, _now.AddHours(-5));
        Assert.That(planResult.IsSuccess, Is.True);
        Assert.That(task.Resources.Single(r => r.InventoryItemId == tool.Id).ReservedQuantity, Is.EqualTo(5m));

        var startResult = task.Start(_now.AddHours(-3));
        Assert.That(startResult.IsSuccess, Is.True);

        var reportResult = task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Finished successfully");
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        _careTaskRepo.Tasks.Add(task);

        var resourceInputs = new List<ResourceVerificationItemDto>
        {
            new(tool.Id, ActualQuantityUsed: null, ReturnedQuantity: 4m, DamagedQuantity: 1m, LostQuantity: 0m)
        };

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            resourceInputs,
            ActualVerifiedDate: _today,
            TotalLaborCost: 200000.00m,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(task.VerifiedAt, Is.EqualTo(_now));
            Assert.That(task.VerifiedByUserId, Is.EqualTo(_ownerId));
            Assert.That(task.TotalLaborCost, Is.EqualTo(200000.00m));
            Assert.That(task.Resources.Single(r => r.InventoryItemId == tool.Id).ReservedQuantity, Is.EqualTo(0m)); // Reservation released
            Assert.That(result.Value.Status, Is.EqualTo("Verified"));
            Assert.That(result.Value.VerifiedAt, Is.EqualTo(_now));

            // Tool pool assertions on InventoryItem per R1-02:
            // Initial: Available = 10. Planning: Available = 5, Reserved = 5.
            // Verification: 4 returned (Reserved->Available), 1 damaged (Reserved->Damaged), 0 lost.
            // Expected: Reserved = 0, Available = 9, Damaged = 1, Lost = 0.
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(9m));
            Assert.That(tool.DamagedQuantity, Is.EqualTo(1m));
            Assert.That(tool.LostQuantity, Is.EqualTo(0m));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));
        });
    }

    [Test]
    public async Task Handle_WhenMaterialActualConsumptionExceedsPlanned_ShouldAllowVerificationAndReleaseReservation()
    {
        // UT-EXV-026: Task in Completed status with planned material (Planned = 10kg, Reserved = 10kg). Input: ActualUsed = 12kg.
        // Returns Result.Success; status becomes Verified; reservation released; inventory deduction delegates to Domain per ADR-019.
        var materialResult = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK 20-20-15", Guid.NewGuid());
        Assert.That(materialResult.IsSuccess, Is.True);
        var material = materialResult.Value;
        var receiptResult = material.RecordStockReceipt(50m, 30000m, _now.AddDays(-10));
        Assert.That(receiptResult.IsSuccess, Is.True);
        _inventoryRepo.Items.Add(material);

        // Natural lifecycle per R1-02: Scheduled -> AddPlannedResource -> Start -> ReportCompletion
        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        var planResult = task.AddPlannedResource(material, 10m, _now.AddHours(-5));
        Assert.That(planResult.IsSuccess, Is.True);
        Assert.That(task.Resources.Single(r => r.InventoryItemId == material.Id).ReservedQuantity, Is.EqualTo(10m));

        var startResult = task.Start(_now.AddHours(-3));
        Assert.That(startResult.IsSuccess, Is.True);

        var reportResult = task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Finished successfully");
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        _careTaskRepo.Tasks.Add(task);

        var resourceInputs = new List<ResourceVerificationItemDto>
        {
            new(material.Id, ActualQuantityUsed: 12m, ReturnedQuantity: null, DamagedQuantity: null, LostQuantity: null)
        };

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            resourceInputs,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(task.Resources.Single(r => r.InventoryItemId == material.Id).ReservedQuantity, Is.EqualTo(0m));
            // Consumable material inventory properties per R1-03:
            // Receipt = 50, ActualUsed = 12 -> OnHand = 38
            // Reservation released -> Reserved = 0
            // MaterialAvailable = OnHand - Reserved = 38
            Assert.That(material.OnHandQuantity, Is.EqualTo(38m));
            Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(material.MaterialAvailableQuantity, Is.EqualTo(38m));
        });
    }

    [Test]
    public async Task Handle_WhenTaskIsRecurring_ShouldCalculateNextExpectedDateFromActualVerifiedDate()
    {
        // UT-EXV-027: Recurring task with CycleIntervalDays = 14. Verified with ActualVerifiedDate = 2026-11-20.
        // Returns Result.Success; CareTask.NextExpectedDate calculated as 2026-12-04 (2026-11-20 + 14 days).
        var recurringTask = CreateCareTaskWithStatusCompleted(cycleIntervalDays: 14);
        _careTaskRepo.Tasks.Add(recurringTask);

        var handler = CreateHandler();
        var actualVerifiedDate = new DateOnly(2026, 11, 20);
        var expectedNextDate = actualVerifiedDate.AddDays(14); // 2026-12-04

        var command = new VerifyCareTaskCommand(
            recurringTask.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: actualVerifiedDate,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(recurringTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(recurringTask.NextExpectedDate, Is.EqualTo(expectedNextDate));
            Assert.That(result.Value.NextExpectedDate, Is.EqualTo(expectedNextDate));
        });
    }

    [Test]
    public async Task Handle_WhenTaskIsNonRecurring_ShouldKeepNextExpectedDateNull()
    {
        // UT-EXV-028: Non-recurring task with CycleIntervalDays = null or 0. Verified successfully.
        // Returns Result.Success; NextExpectedDate remains null.
        var nonRecurringTask = CreateCareTaskWithStatusCompleted(cycleIntervalDays: null);
        _careTaskRepo.Tasks.Add(nonRecurringTask);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            nonRecurringTask.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(nonRecurringTask.Status, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(nonRecurringTask.NextExpectedDate, Is.Null);
            Assert.That(result.Value.NextExpectedDate, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WhenTaskIsInProgress_ShouldReturnInvalidStatusTransition()
    {
        // UT-EXV-029: Task in InProgress status (not Completed yet).
        // Returns Result.Failure with CareTask.InvalidStatusTransition (409 Conflict per SPEC §3.3 ERR-03).
        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var inProgressTask = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(inProgressTask, InitialRowVersion);

        var startResult = inProgressTask.Start(_now.AddHours(-3));
        Assert.That(startResult.IsSuccess, Is.True);
        Assert.That(inProgressTask.Status, Is.EqualTo(CareTaskStatus.InProgress));

        _careTaskRepo.Tasks.Add(inProgressTask);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            inProgressTask.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
    }

    [Test]
    public async Task Handle_WhenTaskHasPlannedResourcesButResourceVerificationsIsNull_ShouldReturnInvalidResourceQuantity()
    {
        // UT-EXV-030: Missing resource inputs for a task that has planned resources.
        // Returns Result.Failure with Domain CareTask.InvalidResourceQuantity (400 Bad Request per SPEC §3.1 ACT-04, ERR-07).
        var materialResult = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Vôi nông nghiệp", Guid.NewGuid());
        Assert.That(materialResult.IsSuccess, Is.True);
        var material = materialResult.Value;
        var receiptResult = material.RecordStockReceipt(100m, 10000m, _now.AddDays(-10));
        Assert.That(receiptResult.IsSuccess, Is.True);
        _inventoryRepo.Items.Add(material);

        var taskResult = CareTask.CreateRoutine(
            _orchard.Id,
            _season.Id,
            _stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(2),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: _season,
            cropSeasonStage: _stage,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Pruning instructions",
            notes: "Routine notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);

        var planResult = task.AddPlannedResource(material, 10m, _now.AddHours(-5));
        Assert.That(planResult.IsSuccess, Is.True);
        Assert.That(task.Resources.Single(r => r.InventoryItemId == material.Id).ReservedQuantity, Is.EqualTo(10m));

        var startResult = task.Start(_now.AddHours(-3));
        Assert.That(startResult.IsSuccess, Is.True);

        var reportResult = task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Finished successfully");
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));

        _careTaskRepo.Tasks.Add(task);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            ResourceVerifications: null, // Null inputs when task has planned resources
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity.Code));
    }

    [Test]
    public async Task Handle_WhenRowVersionIsStale_ShouldReturnConcurrencyConflict()
    {
        var handler = CreateHandler();
        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);

        var command = new VerifyCareTaskCommand(
            _task.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task Handle_WhenTaskIsOwnedByForeignOrchard_ShouldReturnNotFoundMasking()
    {
        var foreignOwnerId = Guid.NewGuid();
        var foreignOrchard = MemberOrchard.Create("VO-02", "Vườn Khác", "Tiền Giang");
        foreignOrchard.AssignOwner(foreignOwnerId);
        _orchardRepo.Orchards.Add(foreignOrchard);

        var foreignZone = Zone.Create(foreignOrchard.Id, "FZ01", "Khu Khác", CreatePolygon(106.2, 10.2, 106.3, 10.3));

        var foreignVarietyId = Guid.NewGuid();
        var foreignBaselineResult = VarietyLifecycle.Create(foreignOrchard.Id, foreignVarietyId, _today, 1);
        Assert.That(foreignBaselineResult.IsSuccess, Is.True);
        var foreignBaseline = foreignBaselineResult.Value;

        var foreignLStageResult = foreignBaseline.AddLifecycleStage(10, "Kinh doanh");
        Assert.That(foreignLStageResult.IsSuccess, Is.True);
        var foreignLStage = foreignLStageResult.Value;

        var foreignSStageResult = foreignLStage.AddSeasonalStage(10, "Ra đọt");
        Assert.That(foreignSStageResult.IsSuccess, Is.True);
        var foreignSStage = foreignSStageResult.Value;

        var foreignSeasonResult = CropSeason.Create(
            foreignZone.Id,
            foreignVarietyId,
            foreignLStage.Id,
            foreignBaseline.Id,
            foreignSStage.Id,
            "Mùa vụ Vườn Khác",
            _today,
            baselineLifecycle: foreignBaseline,
            zone: foreignZone);
        Assert.That(foreignSeasonResult.IsSuccess, Is.True);
        var foreignSeason = foreignSeasonResult.Value;

        var foreignStageResult = foreignSeason.AddStage(foreignSStage.Id, 10, "Giai đoạn 1", _today.AddDays(30));
        Assert.That(foreignStageResult.IsSuccess, Is.True);
        var foreignStage = foreignStageResult.Value;

        var foreignTaskResult = CareTask.CreateRoutine(
            foreignOrchard.Id,
            foreignSeason.Id,
            foreignStage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(3),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: foreignSeason,
            cropSeasonStage: foreignStage,
            targetZoneId: foreignZone.Id,
            targetZone: foreignZone);
        Assert.That(foreignTaskResult.IsSuccess, Is.True);
        var foreignTask = foreignTaskResult.Value;
        FakeCareTaskRepository.SetRowVersion(foreignTask, InitialRowVersion);

        // Transition foreign task to Completed status per R1-01
        var startResult = foreignTask.Start(_now.AddHours(-4));
        Assert.That(startResult.IsSuccess, Is.True);
        var reportResult = foreignTask.ReportCompletion(_now.AddHours(-2), [Guid.NewGuid()], "Foreign completion done");
        Assert.That(reportResult.IsSuccess, Is.True);
        Assert.That(foreignTask.Status, Is.EqualTo(CareTaskStatus.Completed));

        _careTaskRepo.Tasks.Add(foreignTask);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            foreignTask.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
    }

    [Test]
    public async Task Handle_WhenTaskLinkedToRecurringExpectedCareVerifiedEarly_ShouldUpdateExpectedCareDateToNextExpectedDate()
    {
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(_orchard.Id, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Chăm sóc định kỳ").Value;
        var careAction = sStage.AddCareAction("Bón phân định kỳ", CareActionRecurrence.Recurring, 14, null).Value;

        var season = CropSeason.Create(
            _zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ Recurring OD-1",
            _today,
            baselineLifecycle: baseline,
            zone: _zone).Value;

        Assert.That(season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>()).IsSuccess, Is.True);

        var stage = season.Stages.Single(s => s.SeasonalStageId == sStage.Id);
        var expectedCare = stage.ExpectedCares.Single(ec => ec.CareActionId == careAction.Id);
        typeof(ExpectedCare).GetProperty(nameof(ExpectedCare.CareAction))!.SetValue(expectedCare, careAction);

        var task = CareTask.CreateRoutine(
            _orchard.Id,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(5),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            expectedCareId: expectedCare.Id,
            expectedCare: expectedCare,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Recurring care instructions",
            cycleIntervalDays: 14).Value;

        if (task.ExpectedCare is null)
        {
            typeof(CareTask).GetProperty(nameof(CareTask.ExpectedCare))!.SetValue(task, expectedCare);
        }

        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);
        Assert.That(task.Start(_now.AddHours(-3)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Done early").IsSuccess, Is.True);
        _careTaskRepo.Tasks.Add(task);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(task.NextExpectedDate, Is.EqualTo(_today.AddDays(14)));
            Assert.That(expectedCare.ExpectedDate, Is.EqualTo(_today.AddDays(14)));
        });
    }

    [Test]
    public async Task Handle_WhenTaskLinkedToOneTimeExpectedCare_ShouldKeepExpectedCareDateUnchanged()
    {
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(_orchard.Id, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Chăm sóc một lần").Value;
        var careAction = sStage.AddCareAction("Bón lót", CareActionRecurrence.OneTime, null, "Đầu vụ").Value;

        var season = CropSeason.Create(
            _zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ OneTime OD-1",
            _today,
            baselineLifecycle: baseline,
            zone: _zone).Value;

        var initialOneTimeDate = _today.AddDays(10);
        Assert.That(season.ApplyCarePlan(baseline, _today, new Dictionary<Guid, DateOnly>
        {
            [careAction.Id] = initialOneTimeDate
        }).IsSuccess, Is.True);

        var stage = season.Stages.Single(s => s.SeasonalStageId == sStage.Id);
        var expectedCare = stage.ExpectedCares.Single(ec => ec.CareActionId == careAction.Id);
        typeof(ExpectedCare).GetProperty(nameof(ExpectedCare.CareAction))!.SetValue(expectedCare, careAction);

        var task = CareTask.CreateRoutine(
            _orchard.Id,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: _today.AddDays(5),
            executionMethod: CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            expectedCareId: expectedCare.Id,
            expectedCare: expectedCare,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "OneTime care instructions",
            cycleIntervalDays: null).Value;

        if (task.ExpectedCare is null)
        {
            typeof(CareTask).GetProperty(nameof(CareTask.ExpectedCare))!.SetValue(task, expectedCare);
        }

        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);
        Assert.That(task.Start(_now.AddHours(-3)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Done one-time").IsSuccess, Is.True);
        _careTaskRepo.Tasks.Add(task);

        var handler = CreateHandler();
        var command = new VerifyCareTaskCommand(
            task.Id,
            ResourceVerifications: null,
            ActualVerifiedDate: _today,
            TotalLaborCost: null,
            RowVersion: InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(task.NextExpectedDate, Is.Null);
            Assert.That(expectedCare.ExpectedDate, Is.EqualTo(initialOneTimeDate));
        });
    }
}
