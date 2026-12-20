using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Commands.CreateRoutineCareTask;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.CareTasks;

[TestFixture]
public class CreateRoutineCareTaskCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 9);
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 8, 0, 0, TimeSpan.FromHours(7));

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeCropSeasonRepository _cropSeasonRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
    private FakeZoneRepository _zoneRepo = null!;
    private FakePlantingRowRepository _plantingRowRepo = null!;
    private FakePlantRepository _plantRepo = null!;
    private FakeInventoryItemRepository _inventoryRepo = null!;
    private FakeChangeHistoryRepository _historyRepo = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeStageLockTransactionManager _stageLockTransactionManager = null!;

    private Guid _ownerId;
    private MemberOrchard _orchard = null!;
    private Zone _zone = null!;
    private VarietyLifecycle _baseline = null!;
    private CropSeason _season = null!;
    private CropSeasonStage _stage = null!;
    private CareAction _careAction = null!;
    private ExpectedCare _expectedCare = null!;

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

    private static void AddAdjustment(
        SeasonalCarePlan plan,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null)
    {
        var method = typeof(SeasonalCarePlan).GetMethod(
            "AddAdjustment",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        method!.Invoke(plan, [careActionId, originalRule, adjustedRule, reason, effectiveDate, newCycleIntervalDays, null]);
    }

    [SetUp]
    public void SetUp()
    {
        _ownerId = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_ownerId);
        _timeProvider = new FakeTimeProvider(_now);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _stageLockTransactionManager = new FakeStageLockTransactionManager();

        _careTaskRepo = new FakeCareTaskRepository();
        _cropSeasonRepo = new FakeCropSeasonRepository();
        _orchardRepo = new FakeMemberOrchardRepository();
        _zoneRepo = new FakeZoneRepository();
        _plantingRowRepo = new FakePlantingRowRepository();
        _plantRepo = new FakePlantRepository();
        _inventoryRepo = new FakeInventoryItemRepository();
        _historyRepo = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));
        _zoneRepo.Zones.Add(_zone);

        var varietyId = Guid.NewGuid();
        _baseline = VarietyLifecycle.Create(_orchard.Id, varietyId, _today, 1).Value;
        var lStage = _baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        _careAction = sStage.AddCareAction("Tưới nước", CareActionRecurrence.Recurring, 7, null).Value;

        var seasonResult = CropSeason.Create(
            _zone.Id,
            varietyId,
            lStage.Id,
            _baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            _today,
            baselineLifecycle: _baseline,
            zone: _zone);
        Assert.That(seasonResult.IsSuccess, Is.True);
        _season = seasonResult.Value;

        var carePlanResult = _season.ApplyCarePlan(_baseline, _today);
        Assert.That(carePlanResult.IsSuccess, Is.True);
        _season.ActivateInitialStage();

        _stage = _season.Stages.First();
        _expectedCare = _stage.ExpectedCares.First();

        _cropSeasonRepo.Seasons.Add(_season);
    }

    private CreateRoutineCareTaskCommandHandler CreateHandler(
        ICropSeasonRepository? cropSeasonRepository = null,
        IStageLockTransactionManager? stageLockTransactionManager = null) =>
        new(
            _careTaskRepo,
            cropSeasonRepository ?? _cropSeasonRepo,
            _orchardRepo,
            _zoneRepo,
            _plantingRowRepo,
            _plantRepo,
            _inventoryRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider,
            stageLockTransactionManager ?? _stageLockTransactionManager);

    [Test]
    public async Task WhenSeasonNotFound_ShouldReturnCropSeasonNotFound()
    {
        var handler = CreateHandler();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            Guid.NewGuid(),
            _stage.Id,
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenSeasonNotActive_ShouldReturnCropSeasonNotActive()
    {
        var handler = CreateHandler();
        typeof(CropSeason).GetProperty(nameof(CropSeason.Status))!
            .SetValue(_season, CropSeasonStatus.Closed);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.CropSeasonNotActive.Code));
    }

    [Test]
    public async Task WhenStageNotFound_ShouldReturnStageNotFound()
    {
        var handler = CreateHandler();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            Guid.NewGuid(),
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.StageNotFound.Code));
    }

    [Test]
    public async Task WhenStageNotActive_ShouldReturnCrossOrchardTarget()
    {
        var handler = CreateHandler();
        var inactiveStage = _season.AddStage(Guid.NewGuid(), 99, "Giai đoạn chưa bắt đầu", _today.AddDays(40)).Value;

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            inactiveStage.Id,
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
    }

    [Test]
    public async Task WhenDefaultInputProductUnmappedInOrchardInventory_ShouldSucceedWithoutAutoPlannedResource()
    {
        var handler = CreateHandler();
        var unmappedProductId = Guid.NewGuid();
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!
            .SetValue(_careAction, unmappedProductId);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!
            .SetValue(_careAction, 5m);
        _expectedCare.UpdateDate(_today.AddDays(1));

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.ShortageWarnings, Is.Empty);
    }

    [Test]
    public async Task WhenDefaultResourceToolHasFractionalQuantity_ShouldFailWithInvalidResourceQuantity()
    {
        var handler = CreateHandler();
        var toolProductId = Guid.NewGuid();
        var tool = InventoryItem.CreateReusableTool(_orchard.Id, "Kéo cắt cành", Guid.NewGuid(), inputProductId: toolProductId).Value;
        tool.RecordToolPurchase(5, 100000m, _now);
        _inventoryRepo.Items.Add(tool);

        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!
            .SetValue(_careAction, toolProductId);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!
            .SetValue(_careAction, 1.5m);
        _expectedCare.UpdateDate(_today.AddDays(1));

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity.Code));
    }

    [Test]
    public async Task WhenDefaultResourceMaterialShortage_ShouldSucceedWithShortageWarning()
    {
        var handler = CreateHandler();
        var materialProductId = Guid.NewGuid();
        var material = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân bón lá", Guid.NewGuid(), inputProductId: materialProductId).Value;
        material.RecordStockReceipt(5m, 10000m, _now);
        _inventoryRepo.Items.Add(material);

        typeof(CareAction).GetProperty(nameof(CareAction.DefaultInputProductId))!
            .SetValue(_careAction, materialProductId);
        typeof(CareAction).GetProperty(nameof(CareAction.DefaultQuantity))!
            .SetValue(_careAction, 20m);
        _expectedCare.UpdateDate(_today.AddDays(1));

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ShortageWarnings, Has.Count.EqualTo(1));
            Assert.That(result.Value.ShortageWarnings[0].InventoryItemId, Is.EqualTo(material.Id));
            Assert.That(result.Value.ShortageWarnings[0].ShortageQuantity, Is.EqualTo(15m));
        });
    }

    [Test]
    public async Task WhenOrchardNotOwnedByCurrentUser_ShouldReturnCropSeasonNotFound()
    {
        var handler = CreateHandler();
        var foreignOwner = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(foreignOwner);
        handler = CreateHandler();

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenStageNotFoundInSeason_ShouldReturnStageNotFound()
    {
        var handler = CreateHandler();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            Guid.NewGuid(),
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CropSeasonErrors.StageNotFound.Code));
    }

    [Test]
    public async Task WhenZoneNotFoundOrForeign_ShouldReturnZoneNotFound()
    {
        var handler = CreateHandler();
        var missingZoneId = Guid.NewGuid();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            missingZoneId,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenSuccessfulWithoutExpectedCare_ShouldCreateTaskAndRecordChangeHistory()
    {
        var handler = CreateHandler();
        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Làm cỏ khu 1",
            "Ghi chú",
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_careTaskRepo.Tasks, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(_historyRepo.Histories[0].ChangedBy, Is.EqualTo(_ownerId));

            // Verify deferred rowversion provider
            var task = _careTaskRepo.Tasks[0];
            var committedRowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
            FakeCareTaskRepository.SetRowVersion(task, committedRowVersion);
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
        });
    }

    [Test]
    public async Task WhenPlannedResourceToolHasShortage_ShouldSucceedWithShortageWarning()
    {
        var handler = CreateHandler();
        var tool = InventoryItem.CreateReusableTool(_orchard.Id, "Kéo cắt cành", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(1, 100000m, _now); // only 1 tool available
        _inventoryRepo.Items.Add(tool);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Tỉa cành",
            null,
            [new PlannedResourceInput { InventoryItemId = tool.Id, PlannedQuantity = 3m }]); // request 3 tools -> 2 shortage

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ShortageWarnings, Has.Count.EqualTo(1));
            Assert.That(result.Value.ShortageWarnings[0].InventoryItemId, Is.EqualTo(tool.Id));
            Assert.That(result.Value.ShortageWarnings[0].ShortageQuantity, Is.EqualTo(2m));
        });
    }

    [Test]
    public async Task WhenPlannedResourceToolHasFractionalQuantity_ShouldFailWithInvalidResourceQuantity()
    {
        var handler = CreateHandler();
        var tool = InventoryItem.CreateReusableTool(_orchard.Id, "Kéo cắt cành", Guid.NewGuid()).Value;
        tool.RecordToolPurchase(5, 100000m, _now);
        _inventoryRepo.Items.Add(tool);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Tỉa cành",
            null,
            [new PlannedResourceInput { InventoryItemId = tool.Id, PlannedQuantity = 1.5m }]); // fractional tool quantity invalid

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidResourceQuantity.Code));
    }

    [Test]
    public async Task WhenPlannedMaterialHasShortage_ShouldSucceedWithShortageWarning()
    {
        var handler = CreateHandler();
        var material = InventoryItem.CreateConsumableMaterial(_orchard.Id, "Phân NPK", Guid.NewGuid()).Value;
        material.RecordStockReceipt(10m, 50000m, _now); // only 10kg
        _inventoryRepo.Items.Add(material);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Bón phân",
            null,
            [new PlannedResourceInput { InventoryItemId = material.Id, PlannedQuantity = 25m }]); // requires 25kg

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ShortageWarnings, Has.Count.EqualTo(1));
            Assert.That(result.Value.ShortageWarnings[0].InventoryItemId, Is.EqualTo(material.Id));
            Assert.That(result.Value.ShortageWarnings[0].ShortageQuantity, Is.EqualTo(15m));
        });
    }

    [Test]
    public async Task WhenExpectedCareWithInvalidStructuralAdjustmentInterval_ShouldFail()
    {
        var handler = CreateHandler();
        AddAdjustment(
            _season.CarePlan!,
            _careAction.Id,
            "7 days",
            "0 days",
            "Giảm chu kỳ về 0",
            _today,
            newCycleIntervalDays: 0);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStructuralAdjustmentInterval.Code));
    }

    [Test]
    public async Task WhenExpectedCareWithAmbiguousCarePlanAdjustment_ShouldFail()
    {
        var handler = CreateHandler();
        AddAdjustment(
            _season.CarePlan!,
            _careAction.Id,
            "7 days",
            "10 days",
            "Điều chỉnh lần 1",
            _today,
            newCycleIntervalDays: 10);

        AddAdjustment(
            _season.CarePlan!,
            _careAction.Id,
            "7 days",
            "14 days",
            "Điều chỉnh lần 2 cùng ngày",
            _today,
            newCycleIntervalDays: 14);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.AmbiguousCarePlanAdjustment.Code));
    }

    [Test]
    public async Task WhenExpectedCareWithValidStructuralAdjustment_ShouldSnapshotAdjustedInterval()
    {
        var handler = CreateHandler();
        AddAdjustment(
            _season.CarePlan!,
            _careAction.Id,
            "7 days",
            "14 days",
            "Kéo dài chu kỳ do mùa mưa",
            _today,
            newCycleIntervalDays: 14);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var createdTask = _careTaskRepo.Tasks[0];
        Assert.That(createdTask.CycleIntervalDays, Is.EqualTo(14));
    }

    [Test]
    public async Task WhenExpectedCareWithoutAdjustment_ShouldSnapshotBaselineInterval()
    {
        var handler = CreateHandler();

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            null,
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var createdTask = _careTaskRepo.Tasks[0];
        Assert.That(createdTask.CycleIntervalDays, Is.EqualTo(7));
    }

    [Test]
    public async Task WhenTargetScopeIsRow_ShouldCreateTaskWithTargetRow()
    {
        var handler = CreateHandler();
        var row = PlantingRow.Create(_zone.Id, "Hàng 1", CreateLineString(106.01, 10.01, 106.02, 10.02));
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, _zone);
        _plantingRowRepo.PlantingRows.Add(row);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Row,
            null,
            row.Id,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Làm cỏ hàng 1",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var createdTask = _careTaskRepo.Tasks[0];
        Assert.That(createdTask.TargetScope, Is.EqualTo(CareTaskTargetScope.Row));
        Assert.That(createdTask.TargetRowId, Is.EqualTo(row.Id));
    }

    [Test]
    public async Task WhenTargetScopeIsPlant_ShouldCreateTaskWithTargetPlant()
    {
        var handler = CreateHandler();
        var row = PlantingRow.Create(_zone.Id, "Hàng 1", CreateLineString(106.01, 10.01, 106.02, 10.02));
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, _zone);
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.015, 10.015)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow))!.SetValue(position, row);
        var plant = Plant.Create(position.Id, _baseline.VarietyId, _today, _today).Value;
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition))!.SetValue(plant, position);
        _plantRepo.Plants.Add(plant);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Plant,
            null,
            null,
            plant.Id,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Chăm sóc cây số 1",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var createdTask = _careTaskRepo.Tasks[0];
        Assert.That(createdTask.TargetScope, Is.EqualTo(CareTaskTargetScope.Plant));
        Assert.That(createdTask.TargetPlantId, Is.EqualTo(plant.Id));
    }

    [Test]
    public async Task WhenTargetScopeIsSpecificPlants_ShouldCreateTaskWithSpecificPlants()
    {
        var handler = CreateHandler();
        var row = PlantingRow.Create(_zone.Id, "Hàng 1", CreateLineString(106.01, 10.01, 106.02, 10.02));
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.Zone))!.SetValue(row, _zone);
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.015, 10.015)));
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow))!.SetValue(position, row);
        var plant1 = Plant.Create(position.Id, _baseline.VarietyId, _today, _today).Value;
        typeof(Plant).GetProperty(nameof(Plant.PlantPosition))!.SetValue(plant1, position);
        _plantRepo.Plants.Add(plant1);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.SpecificPlants,
            _zone.Id,
            null,
            null,
            [plant1.Id],
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Chăm sóc cụm cây",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var createdTask = _careTaskRepo.Tasks[0];
        Assert.That(createdTask.TargetScope, Is.EqualTo(CareTaskTargetScope.SpecificPlants));
        Assert.That(createdTask.TargetPlants, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task WhenCreatingRoutineTask_ShouldSampleTimeProviderExactlyOnce()
    {
        var callCount = 0;
        var firstInstant = new DateTimeOffset(2026, 11, 8, 23, 59, 59, TimeSpan.Zero);
        var secondInstant = new DateTimeOffset(2026, 11, 9, 17, 0, 1, TimeSpan.Zero);

        var countingTimeProvider = new CountingBoundaryTimeProvider([firstInstant, secondInstant], () => callCount++);

        var handler = new CreateRoutineCareTaskCommandHandler(
            _careTaskRepo,
            _cropSeasonRepo,
            _orchardRepo,
            _zoneRepo,
            _plantingRowRepo,
            _plantRepo,
            _inventoryRepo,
            _historyRepo,
            _currentUser,
            countingTimeProvider,
            _clientIpProvider,
            _stageLockTransactionManager);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            _expectedCare.Id,
            "Kiểm tra single TimeProvider read",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(callCount, Is.EqualTo(1), "CreateRoutineCareTaskCommandHandler must sample TimeProvider exactly once per request per SPEC §4.2.1.");
        });
    }

    // UC-052 Stage-Lock Coordination & Post-Lock Fresh-State Recheck

    [Test]
    public async Task WhenCreatingRoutineTask_ShouldLockStageAndSeasonBeforeRecheckingFreshSeasonState()
    {
        var events = new List<string>();
        var hookedRepo = new HookedCropSeasonRepository(_cropSeasonRepo, methodName => events.Add($"Repo:{methodName}"));
        var lockManager = new FakeStageLockTransactionManager(stageId => events.Add($"Lock:{stageId}"));
        var handler = CreateHandler(hookedRepo, lockManager);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Chăm sóc sau khi lấy khóa stage",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(lockManager.BeginCalls, Is.EqualTo([_stage.Id]));

            Assert.That(lockManager.SeasonLockCalls, Is.EqualTo([_season.Id]));
            Assert.That(events, Is.EqualTo(new[]
            {
                $"Repo:{nameof(ICropSeasonRepository.GetWithZoneByIdAsNoTrackingAsync)}",
                $"Lock:{_stage.Id}",
                $"Repo:{nameof(ICropSeasonRepository.GetForRoutineCareTaskAsync)}",
            }));
            Assert.That(_careTaskRepo.Tasks, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task WhenStageClosesWhileWaitingForStageLock_ShouldRecheckFreshStateAndRejectWithoutPersistingTaskOrHistory()
    {
        var lockManager = new FakeStageLockTransactionManager(_ =>
        {
            // Simulate concurrent stage transition closing the stage while waiting on UPDLOCK, HOLDLOCK.
            typeof(CropSeasonStage).GetProperty(nameof(CropSeasonStage.Status))!
                .SetValue(_stage, CropSeasonStageStatus.Closed);
        });
        var handler = CreateHandler(_cropSeasonRepo, lockManager);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Tạo việc trong lúc stage vừa đóng",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.CrossOrchardTarget.Code));
            Assert.That(lockManager.BeginCalls, Is.EqualTo([_stage.Id]));
            Assert.That(lockManager.LastScope?.CommitCalls ?? 0, Is.EqualTo(0));
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task WhenSeasonClosesWhileWaitingForStageLock_ShouldRecheckFreshStateAndRejectWithCropSeasonNotActive()
    {
        var lockManager = new FakeStageLockTransactionManager(_ =>
        {
            typeof(CropSeason).GetProperty(nameof(CropSeason.Status))!
                .SetValue(_season, CropSeasonStatus.Closed);
        });
        var handler = CreateHandler(_cropSeasonRepo, lockManager);

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Tạo việc trong lúc mùa vụ vừa đóng",
            null,
            null);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.CropSeasonNotActive.Code));
            Assert.That(lockManager.BeginCalls, Is.EqualTo([_stage.Id]));
            Assert.That(lockManager.LastScope?.CommitCalls ?? 0, Is.EqualTo(0));
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void WhenStageLockAcquisitionCancelled_ShouldPropagateOperationCanceledWithoutPersistingTaskOrHistory()
    {
        var lockManager = new FakeStageLockTransactionManager(_ => { }, honorCancellation: true);
        var handler = CreateHandler(_cropSeasonRepo, lockManager);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var command = new CreateRoutineCareTaskCommand(
            CareTaskTargetScope.Zone,
            _zone.Id,
            null,
            null,
            null,
            _today.AddDays(1),
            CareTaskExecutionMethod.Personal,
            _season.Id,
            _stage.Id,
            null,
            "Hủy khi chờ khóa stage",
            null,
            null);

        Assert.ThrowsAsync<OperationCanceledException>(() => handler.Handle(command, cts.Token));
        Assert.Multiple(() =>
        {
            Assert.That(_careTaskRepo.Tasks, Is.Empty);
            Assert.That(_historyRepo.Histories, Is.Empty);
        });
    }

    private sealed class CountingBoundaryTimeProvider(IReadOnlyList<DateTimeOffset> instants, Action onGetUtcNow) : TimeProvider
    {
        private int _index;

        public override DateTimeOffset GetUtcNow()
        {
            onGetUtcNow();
            if (_index < instants.Count)
            {
                return instants[_index++];
            }

            return instants[^1];
        }
    }

    private sealed class HookedCropSeasonRepository(
        ICropSeasonRepository inner,
        Action<string> onRead) : ICropSeasonRepository
    {
        public Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            onRead(nameof(GetByIdAsync));
            return inner.GetByIdAsync(id, ct);
        }

        public Task<CropSeason?> GetWithZoneByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default)
        {
            onRead(nameof(GetWithZoneByIdAsNoTrackingAsync));
            return inner.GetWithZoneByIdAsNoTrackingAsync(id, ct);
        }

        public Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default)
        {
            onRead(nameof(GetWithPlanAndStagesByIdAsync));
            return inner.GetWithPlanAndStagesByIdAsync(id, ct);
        }

        public Task<CropSeason?> GetForRoutineCareTaskAsync(
            Guid id, Guid stageId, Guid? expectedCareId, CancellationToken ct = default)
        {
            onRead(nameof(GetForRoutineCareTaskAsync));
            return inner.GetForRoutineCareTaskAsync(id, stageId, expectedCareId, ct);
        }

        public Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
        {
            onRead(nameof(GetWithPlanAndStagesForUpdateAsync));
            return inner.GetWithPlanAndStagesForUpdateAsync(id, originalRowVersion, ct);
        }

        public Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
            => inner.GetActiveByZoneAndVarietyAsync(zoneId, varietyId, ct);

        public Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
            => inner.HasActiveSeasonAsync(zoneId, varietyId, ct);

        public Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
            => inner.AddAsync(cropSeason, ct);

        public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages)
            => inner.TrackNewCarePlan(season, plan, newStages);

        public void TrackStageReview(
            CropSeason season,
            CropSeasonStage currentStage,
            StageReview review,
            CropSeasonStage? nextActivatedStage,
            IReadOnlyList<ExpectedCare> newExpectedCares)
            => inner.TrackStageReview(season, currentStage, review, nextActivatedStage, newExpectedCares);
    }

    private sealed class FakeStageLockTransactionManager(
        Action<Guid>? onBeginLock = null,
        bool honorCancellation = false) : IStageLockTransactionManager
    {
        public List<Guid> BeginCalls { get; } = [];
        public List<Guid> SeasonLockCalls { get; } = [];
        public FakeStageLockTransactionScope? LastScope { get; private set; }

        public Task<IStageLockTransactionScope> BeginStageAndSeasonLockAsync(
            Guid cropSeasonStageId, Guid cropSeasonId, CancellationToken ct)
        {
            var scope = BeginStageLockAsync(cropSeasonStageId, ct);
            SeasonLockCalls.Add(cropSeasonId);
            return scope;
        }

        public Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default)
        {
            if (honorCancellation)
            {
                ct.ThrowIfCancellationRequested();
            }

            BeginCalls.Add(cropSeasonStageId);
            onBeginLock?.Invoke(cropSeasonStageId);
            LastScope = new FakeStageLockTransactionScope();
            return Task.FromResult<IStageLockTransactionScope>(LastScope);
        }
    }

    private sealed class FakeStageLockTransactionScope : IStageLockTransactionScope
    {
        public int CommitCalls { get; private set; }

        public Task CommitAsync(CancellationToken ct = default)
        {
            CommitCalls++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct = default)
            => Task.CompletedTask;

        public ValueTask DisposeAsync()
            => ValueTask.CompletedTask;
    }
}
