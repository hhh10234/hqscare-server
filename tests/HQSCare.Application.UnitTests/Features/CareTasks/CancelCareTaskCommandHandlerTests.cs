using HQSCare.Application.Features.CareTasks.Commands.CancelCareTask;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class CancelCareTaskCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 9);
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 8, 0, 0, TimeSpan.FromHours(7));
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

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(_orchard.Id, varietyId, _today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        Assert.That(sStage.AddCareAction("Irrigation", CareActionRecurrence.Recurring, 7, null).IsSuccess, Is.True);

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
        Assert.That(_season.ApplyCarePlan(baseline, _today).IsSuccess, Is.True);
        _season.ActivateInitialStage();
        _stage = _season.Stages.Single();

        _task = AddTask();
    }

    private CareTask AddTask(ExpectedCare? expectedCare = null)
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
            expectedCareId: expectedCare?.Id,
            expectedCare: expectedCare,
            targetZoneId: _zone.Id,
            targetZone: _zone,
            workInstructions: "Initial instructions",
            notes: "Initial notes");
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;
        // The in-memory repository stores the tracked aggregate that the SQL cancellation query loads.
        typeof(CareTask).GetProperty(nameof(CareTask.ExpectedCare))!.SetValue(task, expectedCare);
        FakeCareTaskRepository.SetRowVersion(task, InitialRowVersion);
        _careTaskRepo.Tasks.Add(task);
        return task;
    }

    private CancelCareTaskCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _inventoryRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    [Test]
    public async Task WhenRowVersionIsStale_ShouldReturnConcurrencyConflict()
    {
        var handler = CreateHandler();
        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);

        var command = new CancelCareTaskCommand(_task.Id, "Lý do hủy", staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task WhenTaskNotFoundOrForeign_ShouldReturnNotFound()
    {
        var handler = CreateHandler();
        var missingTaskId = Guid.NewGuid();

        var command = new CancelCareTaskCommand(missingTaskId, "Lý do hủy", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenTaskAlreadyCompletedOrCancelled_ShouldReturnInvalidStatusTransition()
    {
        var handler = CreateHandler();
        typeof(CareTask).GetProperty(nameof(CareTask.Status))!.SetValue(_task, CareTaskStatus.Completed);

        var command = new CancelCareTaskCommand(_task.Id, "Hủy task đã hoàn thành", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
    }

    [TestCase(null, ExpectedCareComplianceStatus.Planned)]
    [TestCase(CareTaskStatus.Cancelled, ExpectedCareComplianceStatus.Planned)]
    [TestCase(CareTaskStatus.Scheduled, ExpectedCareComplianceStatus.TaskScheduled)]
    public async Task WhenCancellingLinkedTask_ShouldUpdateExpectedCareBasedOnOtherTasks(
        CareTaskStatus? otherTaskStatus,
        ExpectedCareComplianceStatus expectedStatus)
    {
        var expectedCare = _stage.ExpectedCares.Single();
        expectedCare.MarkTaskScheduled();
        var task = AddTask(expectedCare);
        if (otherTaskStatus.HasValue)
        {
            var otherTask = AddTask(expectedCare);
            if (otherTaskStatus == CareTaskStatus.Cancelled)
            {
                Assert.That(otherTask.Cancel("Obsolete task", _now).IsSuccess, Is.True);
            }
        }

        var command = new CancelCareTaskCommand(task.Id, "Cancel routine care", InitialRowVersionBase64);
        var result = await CreateHandler().Handle(command, TestContext.CurrentContext.CancellationToken);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(expectedCare.ComplianceStatus, Is.EqualTo(expectedStatus));
        });
    }

    [Test]
    public async Task WhenCancellingSuccessfully_ShouldReleaseReservationsAndUpdateStatus()
    {
        var handler = CreateHandler();
        var material = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 50000m, _now);
        _inventoryRepo.Items.Add(material);
        _task.AddPlannedResource(material, 10m, _now);
        Assert.That(material.ReservedQuantity, Is.EqualTo(10m));

        var command = new CancelCareTaskCommand(_task.Id, "Dừng kế hoạch chăm sóc đợt này", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.Cancelled));
            Assert.That(_task.CancellationReason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));
            Assert.That(material.ReservedQuantity, Is.EqualTo(0m));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));
            Assert.That(_historyRepo.Histories[0].ChangedFields, Is.EqualTo("Status,CancellationReason"));
            Assert.That(_historyRepo.Histories[0].Reason, Is.EqualTo("Dừng kế hoạch chăm sóc đợt này"));

            var committedRowVersion = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };
            FakeCareTaskRepository.SetRowVersion(_task, committedRowVersion);
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
        });
    }
}
