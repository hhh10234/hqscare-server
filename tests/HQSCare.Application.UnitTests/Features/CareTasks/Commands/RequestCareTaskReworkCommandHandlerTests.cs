using HQSCare.Application.Features.CareTasks.Commands.RequestCareTaskRework;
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
public class RequestCareTaskReworkCommandHandlerTests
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
            workInstructions: "Initial work instructions",
            notes: "Initial notes");
        _task = taskResult.Value;
        FakeCareTaskRepository.SetRowVersion(_task, InitialRowVersion);
        _careTaskRepo.Tasks.Add(_task);
    }

    private RequestCareTaskReworkCommandHandler CreateHandler() =>
        new(
            _careTaskRepo,
            _orchardRepo,
            _historyRepo,
            _currentUser,
            _timeProvider,
            _clientIpProvider);

    [Test]
    public async Task Handle_WhenTaskIsCompletedWithProof_ShouldTransitionToInProgressAndMoveCurrentToHistory()
    {
        // UT-EXV-017: Task in Completed status with existing CurrentCompletion containing photo proof.
        // Returns Result.Success; status becomes InProgress; CurrentCompletion is moved to History; Current is null.
        var startedAt = _now.AddHours(-4);
        var completedAt = _now.AddHours(-2);
        var photoId = Guid.NewGuid();

        _task.Start(startedAt);
        _task.ReportCompletion(completedAt, [photoId], "Initial pruning done");
        Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(_task.CurrentCompletion, Is.Not.Null);

        var handler = CreateHandler();
        var reworkReason = "Needs deeper pruning on northern branches";
        var command = new RequestCareTaskReworkCommand(_task.Id, reworkReason, InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.InProgress));
            Assert.That(_task.CurrentCompletion, Is.Null);
            Assert.That(_task.CompletionHistory, Has.Count.EqualTo(1));
            Assert.That(_task.CompletionHistory[0].ReworkReason, Is.EqualTo(reworkReason));
            Assert.That(_task.CompletionHistory[0].ReworkRequestedAt, Is.EqualTo(_now));
            Assert.That(_task.CompletionHistory[0].ReworkRequestedByUserId, Is.EqualTo(_ownerId));

            // CompletedAt in response is null per SPEC §3.1 ACT-03 (reflects CurrentCompletion?.CompletedAt)
            Assert.That(result.Value.CompletedAt, Is.Null);
            Assert.That(result.Value.Status, Is.EqualTo("InProgress"));

            Assert.That(_historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(_historyRepo.Histories[0].ClientIp, Is.EqualTo("192.168.1.100"));
            Assert.That(_historyRepo.Histories[0].Action, Is.EqualTo("Update"));
            Assert.That(_historyRepo.Histories[0].Reason, Is.EqualTo(reworkReason));
        });
    }

    [TestCase(CareTaskStatus.Scheduled)]
    [TestCase(CareTaskStatus.InProgress)]
    [TestCase(CareTaskStatus.Verified)]
    public async Task Handle_WhenTaskIsNotInCompletedStatus_ShouldReturnInvalidStatusTransition(CareTaskStatus nonCompletedStatus)
    {
        // UT-EXV-018: Task in InProgress or Verified status (or Scheduled).
        // Returns Result.Failure with CareTask.InvalidStatusTransition (409 Conflict per SPEC §3.3 ERR-03).
        if (nonCompletedStatus == CareTaskStatus.InProgress)
        {
            _task.Start(_now.AddHours(-1));
        }
        else if (nonCompletedStatus == CareTaskStatus.Verified)
        {
            _task.Start(_now.AddHours(-2));
            _task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Completed");
            _task.Verify(_ownerId, _ownerId, _now);
        }

        Assert.That(_task.Status, Is.EqualTo(nonCompletedStatus));

        var handler = CreateHandler();
        var command = new RequestCareTaskReworkCommand(_task.Id, "Reason", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
    }

    [Test]
    public async Task Handle_WhenTaskIsCompletedButCurrentCompletionIsNull_ShouldReturnInvalidStatusTransition()
    {
        // UT-EXV-019: Task in Completed status but CurrentCompletion == null (inconsistent state).
        // Returns Result.Failure with CareTask.InvalidStatusTransition (409 Conflict per SPEC §3.1 ACT-03).
        typeof(CareTask).GetProperty(nameof(CareTask.Status))!.SetValue(_task, CareTaskStatus.Completed);
        typeof(CareTask).GetProperty(nameof(CareTask.CompletionPayload))!.SetValue(_task, null);
        Assert.That(_task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(_task.CurrentCompletion, Is.Null);

        var handler = CreateHandler();
        var command = new RequestCareTaskReworkCommand(_task.Id, "Reason", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.InvalidStatusTransition.Code));
    }

    [Test]
    public async Task Handle_WhenRowVersionIsStale_ShouldReturnConcurrencyConflict()
    {
        // UT-EXV-020: Stale RowVersion provided on RequestCareTaskReworkCommand.
        // Returns Result.Failure with Common.ConcurrencyConflict (409 Conflict per SPEC §3.1 API-02, ERR-02).
        _task.Start(_now.AddHours(-2));
        _task.ReportCompletion(_now.AddHours(-1), [Guid.NewGuid()], "Completed");

        var handler = CreateHandler();
        var staleRowVersion = RowVersionHelper.ToBase64([9, 9, 9, 9, 9, 9, 9, 9]);
        var command = new RequestCareTaskReworkCommand(_task.Id, "Valid reason", staleRowVersion);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
    }

    [Test]
    public async Task Handle_WhenTaskIsOwnedByForeignOrchard_ShouldReturnNotFoundMasking()
    {
        // Foreign orchard task returns 404 CareTask.NotFound per SEC-02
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

        // Transition foreign task to Completed status with valid photo proof per R1-01
        var startResult = foreignTask.Start(_now.AddHours(-4));
        Assert.That(startResult.IsSuccess, Is.True);
        var reportResult = foreignTask.ReportCompletion(_now.AddHours(-2), [Guid.NewGuid()], "Foreign completion done");
        Assert.That(reportResult.IsSuccess, Is.True);

        _careTaskRepo.Tasks.Add(foreignTask);

        var handler = CreateHandler();
        var command = new RequestCareTaskReworkCommand(foreignTask.Id, "Valid reason", InitialRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(CareTaskErrors.NotFoundCode));
    }
}
