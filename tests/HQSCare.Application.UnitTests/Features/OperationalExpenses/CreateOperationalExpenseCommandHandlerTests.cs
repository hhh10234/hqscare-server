using System.Text.Json;
using HQSCare.Application.Features.OperationalExpenses.Commands.CreateOperationalExpense;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.OperationalExpenses;

[TestFixture]
public class CreateOperationalExpenseCommandHandlerTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly Today = new(2026, 11, 10);
    private static readonly DateTimeOffset FixedClockNow = new(2026, 11, 11, 3, 0, 0, TimeSpan.Zero);

    private Guid _owner;
    private MemberOrchard _orchard = null!;
    private FakeMemberOrchardRepository _orchardRepository = null!;
    private FakeOperationalExpenseRepository _expenseRepository = null!;
    private FakeCareTaskRepository _taskRepository = null!;
    private FakeZoneRepository _zoneRepository = null!;
    private FakeCropSeasonRepository _cropSeasonRepository = null!;
    private FakeChangeHistoryRepository _historyRepository = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeClientIpProvider _clientIpProvider = null!;
    private FakeTimeProvider _clock = null!;

    private CreateOperationalExpenseCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _owner = Guid.NewGuid();
        _currentUser = new FakeCurrentUser(_owner);
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _clock = new FakeTimeProvider(FixedClockNow);

        _orchardRepository = new FakeMemberOrchardRepository();
        _orchard = MemberOrchard.Create("VO-EXP-01", "Main Orchard", "Ben Tre", ownerId: _owner);
        _orchardRepository.Orchards.Add(_orchard);

        _expenseRepository = new FakeOperationalExpenseRepository();
        _taskRepository = new FakeCareTaskRepository();
        _zoneRepository = new FakeZoneRepository();
        _cropSeasonRepository = new FakeCropSeasonRepository();
        _historyRepository = new FakeChangeHistoryRepository();

        _handler = new CreateOperationalExpenseCommandHandler(
            _orchardRepository,
            _expenseRepository,
            _taskRepository,
            _zoneRepository,
            _cropSeasonRepository,
            _historyRepository,
            _currentUser,
            _clientIpProvider,
            _clock);
    }

    [Test]
    public async Task Handle_NoRelatedTarget_AddsExpenseAndAudit()
    {
        var command = CreateValidCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_expenseRepository.Added, Has.Count.EqualTo(1));
        var expense = _expenseRepository.Added[0];
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(expense.Id));
            Assert.That(expense.MemberOrchardId, Is.EqualTo(_orchard.Id));
            Assert.That(expense.ExpenseDate, Is.EqualTo(Today));
            Assert.That(expense.Amount, Is.EqualTo(1500000.50m));
            Assert.That(expense.Category, Is.EqualTo(ExpenseCategory.Transport));
            Assert.That(expense.Note, Is.EqualTo("Truck rental"));
            Assert.That(expense.RelatedCareTaskId, Is.Null);
            Assert.That(expense.RelatedZoneId, Is.Null);
            Assert.That(expense.RelatedCropSeasonId, Is.Null);
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_Success_AuditUsesActorClockAndClientIp()
    {
        var command = CreateValidCommand();

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var expense = _expenseRepository.Added[0];
        var history = _historyRepository.Histories[0];

        using var doc = JsonDocument.Parse(history.NewValues!);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(history.EntityType, Is.EqualTo("OperationalExpense"));
            Assert.That(history.EntityId, Is.EqualTo(expense.Id));
            Assert.That(history.Action, Is.EqualTo("Create"));
            Assert.That(history.ChangedFields, Is.EqualTo("ExpenseDate,Amount,Category,Note,RelatedCareTaskId,RelatedZoneId,RelatedCropSeasonId"));
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(_owner));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedAt, Is.EqualTo(_clock.GetUtcNow()));
            Assert.That(history.ClientIp, Is.EqualTo("192.168.1.100"));

            Assert.That(root.GetProperty(nameof(OperationalExpense.Amount)).GetDecimal(), Is.EqualTo(1500000.50m));
            Assert.That(root.GetProperty(nameof(OperationalExpense.Category)).GetString(), Is.EqualTo("Transport"));
            Assert.That(root.GetProperty(nameof(OperationalExpense.ExpenseDate)).GetString(), Is.EqualTo("2026-11-10"));
            Assert.That(history.NewValues, Does.Not.Contain("192.168.1.100"));
        });
    }

    [Test]
    public async Task Handle_RelatedZoneOfOrchard_LinksZone()
    {
        var zone = CreateZone(_orchard.Id);
        _zoneRepository.Zones.Add(zone);
        var command = CreateValidCommand(zoneId: zone.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_expenseRepository.Added, Has.Count.EqualTo(1));
            Assert.That(_expenseRepository.Added[0].RelatedZoneId, Is.EqualTo(zone.Id));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_RelatedCropSeasonOfOrchard_LinksSeason()
    {
        var zone = CreateZone(_orchard.Id);
        _zoneRepository.Zones.Add(zone);
        var season = CreateSeason(_orchard.Id, zone);
        _cropSeasonRepository.Seasons.Add(season);
        var command = CreateValidCommand(cropSeasonId: season.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_expenseRepository.Added, Has.Count.EqualTo(1));
            Assert.That(_expenseRepository.Added[0].RelatedCropSeasonId, Is.EqualTo(season.Id));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_RelatedScheduledCareTaskOfOrchard_LinksTask()
    {
        var zone = CreateZone(_orchard.Id);
        _zoneRepository.Zones.Add(zone);
        var season = CreateSeason(_orchard.Id, zone);
        _cropSeasonRepository.Seasons.Add(season);
        var task = CreateTask(_orchard.Id, zone, season);
        _taskRepository.Tasks.Add(task);
        var command = CreateValidCommand(careTaskId: task.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_expenseRepository.Added, Has.Count.EqualTo(1));
            Assert.That(_expenseRepository.Added[0].RelatedCareTaskId, Is.EqualTo(task.Id));
            Assert.That(_historyRepository.Histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_OrchardNotFound_ReturnsMemberOrchardNotFound()
    {
        var foreignOrchardId = Guid.NewGuid();
        var command = new CreateOperationalExpenseCommand(foreignOrchardId, Today, 1500000.50m, ExpenseCategory.Transport, "Truck rental", null, null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(foreignOrchardId)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OrchardOfAnotherOwner_ReturnsMemberOrchardNotFound()
    {
        var otherOwner = Guid.NewGuid();
        var otherOrchard = MemberOrchard.Create("VO-EXP-02", "Other Orchard", "Vinh Long", ownerId: otherOwner);
        _orchardRepository.Orchards.Add(otherOrchard);
        var command = new CreateOperationalExpenseCommand(otherOrchard.Id, Today, 1500000.50m, ExpenseCategory.Transport, "Truck rental", null, null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(otherOrchard.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_OrchardCheckedBeforeLinks()
    {
        var otherOwner = Guid.NewGuid();
        var otherOrchard = MemberOrchard.Create("VO-EXP-02", "Other Orchard", "Vinh Long", ownerId: otherOwner);
        _orchardRepository.Orchards.Add(otherOrchard);
        var missingZoneId = Guid.NewGuid();
        var command = new CreateOperationalExpenseCommand(otherOrchard.Id, Today, 1500000.50m, ExpenseCategory.Transport, "Truck rental", null, missingZoneId, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(otherOrchard.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CareTaskNotFound_ReturnsCareTaskNotFound()
    {
        var missingTaskId = Guid.NewGuid();
        var command = CreateValidCommand(careTaskId: missingTaskId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(missingTaskId)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CareTaskOfAnotherOrchard_ReturnsCareTaskNotFound()
    {
        var otherOrchard = MemberOrchard.Create("VO-EXP-02", "Other Orchard", "Vinh Long", ownerId: Guid.NewGuid());
        _orchardRepository.Orchards.Add(otherOrchard);
        var otherZone = CreateZone(otherOrchard.Id, "ZO01", "Other Zone");
        var otherSeason = CreateSeason(otherOrchard.Id, otherZone);
        var otherTask = CreateTask(otherOrchard.Id, otherZone, otherSeason);
        _taskRepository.Tasks.Add(otherTask);
        var command = CreateValidCommand(careTaskId: otherTask.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CareTaskErrors.NotFound(otherTask.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CancelledCareTask_ReturnsRelatedCareTaskCancelled()
    {
        var zone = CreateZone(_orchard.Id);
        _zoneRepository.Zones.Add(zone);
        var season = CreateSeason(_orchard.Id, zone);
        _cropSeasonRepository.Seasons.Add(season);
        var task = CreateTask(_orchard.Id, zone, season);
        var cancelResult = task.Cancel("No longer needed", _clock.GetUtcNow());
        Assert.That(cancelResult.IsSuccess, Is.True);
        _taskRepository.Tasks.Add(task);
        var command = CreateValidCommand(careTaskId: task.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.RelatedCareTaskCancelled));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_ZoneNotFound_ReturnsZoneNotFound()
    {
        var missingZoneId = Guid.NewGuid();
        var command = CreateValidCommand(zoneId: missingZoneId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(ZoneErrors.NotFound(missingZoneId)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_ZoneOfAnotherOrchard_ReturnsZoneNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var foreignZone = CreateZone(otherOrchardId, "ZF01", "Foreign Zone");
        _zoneRepository.Zones.Add(foreignZone);
        var command = CreateValidCommand(zoneId: foreignZone.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(ZoneErrors.NotFound(foreignZone.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CropSeasonNotFound_ReturnsCropSeasonNotFound()
    {
        var missingSeasonId = Guid.NewGuid();
        var command = CreateValidCommand(cropSeasonId: missingSeasonId);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.NotFound(missingSeasonId)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CropSeasonOfAnotherOrchard_ReturnsCropSeasonNotFound()
    {
        var otherOrchardId = Guid.NewGuid();
        var foreignZone = CreateZone(otherOrchardId, "ZF02", "Foreign Zone 2");
        _zoneRepository.Zones.Add(foreignZone);
        var foreignSeason = CreateSeason(otherOrchardId, foreignZone);
        _cropSeasonRepository.Seasons.Add(foreignSeason);
        var command = CreateValidCommand(cropSeasonId: foreignSeason.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.NotFound(foreignSeason.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_CropSeasonZoneMissing_ReturnsCropSeasonNotFound()
    {
        var zone = CreateZone(_orchard.Id);
        var season = CreateSeason(_orchard.Id, zone);
        _cropSeasonRepository.Seasons.Add(season);
        var command = CreateValidCommand(cropSeasonId: season.Id);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(CropSeasonErrors.NotFound(season.Id)));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_DomainRejectsAmount_ReturnsDomainErrorWithoutWriting()
    {
        var command = new CreateOperationalExpenseCommand(_orchard.Id, Today, 0m, ExpenseCategory.Transport, "Zero amount", null, null, null);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(OperationalExpenseErrors.InvalidAmount));
            Assert.That(_expenseRepository.Added, Is.Empty);
            Assert.That(_historyRepository.Histories, Is.Empty);
        });
    }

    private CreateOperationalExpenseCommand CreateValidCommand(
        Guid? careTaskId = null,
        Guid? zoneId = null,
        Guid? cropSeasonId = null)
    {
        return new CreateOperationalExpenseCommand(
            _orchard.Id,
            Today,
            1500000.50m,
            ExpenseCategory.Transport,
            "  Truck rental  ",
            careTaskId,
            zoneId,
            cropSeasonId);
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static Zone CreateZone(Guid orchardId, string code = "Z01", string name = "Khu 1")
    {
        var polygon = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        return Zone.Create(orchardId, code, name, polygon);
    }

    private static (VarietyLifecycle baseline, LifecycleStage lStage, SeasonalStage sStage) CreateTestBaseline(Guid orchardId, Guid varietyId)
    {
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, Today, 1).Value;
        var lStage = baseline.AddLifecycleStage(10, "Kinh doanh").Value;
        var sStage = lStage.AddSeasonalStage(10, "Ra đọt").Value;
        return (baseline, lStage, sStage);
    }

    private static CropSeason CreateSeason(Guid orchardId, Zone zone)
    {
        var varietyId = Guid.NewGuid();
        var (baseline, lStage, sStage) = CreateTestBaseline(orchardId, varietyId);
        return CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Mùa vụ 2026",
            Today,
            baselineLifecycle: baseline,
            zone: zone).Value;
    }

    private static CareTask CreateTask(Guid orchardId, Zone zone, CropSeason season)
    {
        var stageResult = season.AddStage(season.InitialSeasonalStageId, 10, "Giai đoạn 1", Today.AddDays(30));
        var stage = stageResult.Value;

        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            executionDate: Today.AddDays(1),
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);
        return taskResult.Value;
    }

    private sealed class FakeOperationalExpenseRepository : IOperationalExpenseRepository
    {
        public List<OperationalExpense> Added { get; } = [];

        public Task<OperationalExpense?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            return Task.FromResult(Added.FirstOrDefault(e => e.Id == id));
        }

        public Task AddAsync(OperationalExpense expense, CancellationToken ct = default)
        {
            Added.Add(expense);
            return Task.CompletedTask;
        }
    }
}
