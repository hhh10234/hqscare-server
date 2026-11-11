using HQSCare.Application.Features.CareTasks.Commands.UpdateCareTaskDetails;
using HQSCare.Application.Features.CareTasks.DTOs;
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
public class UpdateCareTaskDetailsCommandHandlerTests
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
            workInstructions: "Initial instructions",
            notes: "Initial notes");
        _task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(_task, InitialRowVersion);
        _careTaskRepo.Tasks.Add(_task);
    }

    private UpdateCareTaskDetailsCommandHandler CreateHandler() =>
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

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "Updated",
            "Updated",
            CareTaskExecutionMethod.Worker,
            null,
            staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task WhenTaskNotFoundOrForeign_ShouldReturnNotFound()
    {
        var handler = CreateHandler();
        var missingTaskId = Guid.NewGuid();

        var command = new UpdateCareTaskDetailsCommand(
            missingTaskId,
            "Updated",
            "Updated",
            CareTaskExecutionMethod.Worker,
            null,
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenTaskStatusNotScheduled_ShouldReturnDetailsLockedAfterStart()
    {
        var handler = CreateHandler();
        _task.Start(_now);

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "Updated",
            "Updated",
            CareTaskExecutionMethod.Worker,
            null,
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
    }

    [Test]
    public async Task WhenUpdatingDetailsSuccessfully_ShouldUpdateAndRecordChangeHistory()
    {
        var handler = CreateHandler();

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "New instructions",
            "New notes",
            CareTaskExecutionMethod.Worker,
            null, // retain existing resources
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.WorkInstructions, Is.EqualTo("New instructions"));
            Assert.That(_task.Notes, Is.EqualTo("New notes"));
            Assert.That(_task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));

            var committedRowVersion = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };
            FakeCareTaskRepository.SetRowVersion(_task, committedRowVersion);
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
        });
    }

    [Test]
    public async Task WhenPlannedResourcesProvidedAsEmptyArray_ShouldClearAllResources()
    {
        var handler = CreateHandler();
        var material = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(100m, 50000m, _now);
        _inventoryRepo.Items.Add(material);
        _task.AddPlannedResource(material, 10m, _now);
        Assert.That(_task.Resources, Has.Count.EqualTo(1));

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "Updated instructions",
            "Updated notes",
            CareTaskExecutionMethod.Personal,
            PlannedResources: [], // empty array -> release all resources
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.Resources, Is.Empty);
            Assert.That(material.ReservedQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task WhenPlannedResourcesUpdatedWithNewAndModified_ShouldUpdateResourcesAndReservations()
    {
        var handler = CreateHandler();
        var mat1 = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK", Guid.NewGuid()).Value;
        mat1.RecordStockReceipt(100m, 50000m, _now);
        _inventoryRepo.Items.Add(mat1);
        _task.AddPlannedResource(mat1, 10m, _now);

        var mat2 = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân Hữu Cơ", Guid.NewGuid()).Value;
        mat2.RecordStockReceipt(50m, 20000m, _now);
        _inventoryRepo.Items.Add(mat2);

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "Updated instructions",
            "Updated notes",
            CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = mat1.Id, PlannedQuantity = 25m }, // increase mat1 from 10 to 25
                new PlannedResourceInputDto { InventoryItemId = mat2.Id, PlannedQuantity = 15m }  // add new mat2
            ],
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.Resources, Has.Count.EqualTo(2));
            Assert.That(mat1.ReservedQuantity, Is.EqualTo(25m));
            Assert.That(mat2.ReservedQuantity, Is.EqualTo(15m));
        });
    }

    [Test]
    public async Task WhenPlannedResourcesHaveShortage_ShouldReturnShortageWarnings()
    {
        var handler = CreateHandler();
        var mat = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK", Guid.NewGuid()).Value;
        mat.RecordStockReceipt(10m, 50000m, _now); // only 10 available
        _inventoryRepo.Items.Add(mat);

        var command = new UpdateCareTaskDetailsCommand(
            _task.Id,
            "Updated instructions",
            "Updated notes",
            CareTaskExecutionMethod.Personal,
            PlannedResources:
            [
                new PlannedResourceInputDto { InventoryItemId = mat.Id, PlannedQuantity = 20m } // requires 20, shortage of 10
            ],
            InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ShortageWarnings, Has.Count.EqualTo(1));
            Assert.That(result.Value.ShortageWarnings[0].InventoryItemId, Is.EqualTo(mat.Id));
            Assert.That(result.Value.ShortageWarnings[0].ShortageQuantity, Is.EqualTo(10m));
        });
    }
}
