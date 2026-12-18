using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Commands.RescheduleCareTask;
using HQSCare.Application.Features.CareTasks.Common;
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
public class RescheduleCareTaskCommandHandlerTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 9);
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 8, 0, 0, TimeSpan.FromHours(7));
    private static readonly byte[] InitialRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string InitialRowVersionBase64 = RowVersionHelper.ToBase64(InitialRowVersion);

    private FakeCareTaskRepository _careTaskRepo = null!;
    private FakeMemberOrchardRepository _orchardRepo = null!;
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
        _historyRepo = new FakeChangeHistoryRepository();

        _orchard = MemberOrchard.Create("Vườn Thử Nghiệm", "Bến Tre");
        _orchard.AssignOwner(_ownerId);
        _orchardRepo.Orchards.Add(_orchard);

        _zone = Zone.Create(_orchard.Id, "Khu 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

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
            notes: "Initial notes",
            cycleIntervalDays: 7);
        _task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(_task, InitialRowVersion);
        _careTaskRepo.Tasks.Add(_task);
    }

    private RescheduleCareTaskCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider,
            new FakeCropSeasonRepository(),
            new UnexpectedStageLocks(),
            new RoutineCareTaskScheduling(_careTaskRepo, new FakeZoneRepository(), new FakePlantingRowRepository(),
                new FakePlantRepository(), new FakeInventoryItemRepository(), _historyRepo, _currentUser, _timeProvider,
                _clientIpProvider, null, null));

    private sealed class UnexpectedStageLocks : IStageLockTransactionManager
    {
        public Task<IStageLockTransactionScope> BeginStageLockAsync(Guid cropSeasonStageId, CancellationToken ct = default)
            => throw new InvalidOperationException("These unit test cases have no linked ExpectedCare.");
    }

    [Test]
    public async Task WhenRowVersionIsStale_ShouldReturnConcurrencyConflict()
    {
        var handler = CreateHandler();
        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);

        var command = new RescheduleCareTaskCommand(_task.Id, _today.AddDays(5), "Dời ngày", staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task WhenTaskNotFoundOrForeign_ShouldReturnNotFound()
    {
        var handler = CreateHandler();
        var missingTaskId = Guid.NewGuid();

        var command = new RescheduleCareTaskCommand(missingTaskId, _today.AddDays(5), "Dời ngày", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
    }

    [Test]
    public async Task WhenTaskStatusNotScheduled_ShouldReturnTaskNotScheduled()
    {
        var handler = CreateHandler();
        _task.Start(_now);

        var command = new RescheduleCareTaskCommand(_task.Id, _today.AddDays(5), "Dời ngày", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.DetailsLockedAfterStart.Code));
    }

    [Test]
    public async Task WhenNewExecutionDateInPast_ShouldReturnPastExecutionDateNotAllowed()
    {
        var handler = CreateHandler();
        var pastDate = _today.AddDays(-1);

        var command = new RescheduleCareTaskCommand(_task.Id, pastDate, "Dời về quá khứ", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.PastExecutionDateNotAllowed.Code));
    }

    [Test]
    public async Task WhenReschedulingSuccessfully_ShouldUpdateDateAndPreserveCycleIntervalSnapshot()
    {
        var handler = CreateHandler();
        var newDate = _today.AddDays(10);

        var command = new RescheduleCareTaskCommand(_task.Id, newDate, "Mưa lớn hoãn lại", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.ExecutionDate, Is.EqualTo(newDate));
            Assert.That(result.Value.ExecutionDate, Is.EqualTo(newDate));
            Assert.That(_task.CycleIntervalDays, Is.EqualTo(7));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));
            Assert.That(_historyRepo.Histories[0].ChangedFields, Is.EqualTo("ExecutionDate"));
            Assert.That(_historyRepo.Histories[0].Reason, Is.EqualTo("Mưa lớn hoãn lại"));

            var committedRowVersion = new byte[] { 8, 7, 6, 5, 4, 3, 2, 1 };
            FakeCareTaskRepository.SetRowVersion(_task, committedRowVersion);
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
        });
    }

    [Test]
    public async Task WhenReschedulingSuccessfully_ShouldRecordOldAndNewExecutionDateInChangeHistory()
    {
        var handler = CreateHandler();
        Assert.That(_task.ExecutionDate, Is.Not.Null);
        var originalExecutionDate = _task.ExecutionDate!.Value;
        var newDate = _today.AddDays(10);

        var command = new RescheduleCareTaskCommand(_task.Id, newDate, "Weather delay", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));

        var history = _historyRepo.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.OldValues, Is.Not.Null.And.Not.Empty,
                "ChangeHistory.OldValues must record previous ExecutionDate JSON before reschedule.");
            Assert.That(history.NewValues, Is.Not.Null.And.Not.Empty,
                "ChangeHistory.NewValues must record updated ExecutionDate JSON after reschedule.");
            Assert.That(history.OldValues, Does.Not.Contain("192.168.1.100"),
                "ClientIp must stay in dedicated ClientIp column and never leak into OldValues.");
        });

        using var oldDoc = JsonDocument.Parse(history.OldValues!);
        using var newDoc = JsonDocument.Parse(history.NewValues!);
        Assert.Multiple(() =>
        {
            Assert.That(oldDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(originalExecutionDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(newDoc.RootElement.GetProperty("ExecutionDate").GetString(),
                Is.EqualTo(newDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        });
    }
}
