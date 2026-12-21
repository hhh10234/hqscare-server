using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class CareTaskReportRoleTests
{
    private static readonly DateOnly _start = new(2026, 12, 31);
    private static readonly DateTimeOffset _now = new(2026, 12, 31, 7, 0, 0, TimeSpan.Zero);

    private static (Zone Zone, CropSeason Season, CropSeasonStage Stage, ExpectedCare Care) Context()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, _start, 1).Value;
        var lifecycle = baseline.AddLifecycleStage(1, "Productive").Value;
        var phase = lifecycle.AddSeasonalStage(1, "Flowering").Value;
        var action = phase.AddCareAction("Scouting", CareActionRecurrence.OneTime, null, "Buds",
            enforcementLevel: CareEnforcementLevel.Mandatory, allowedToleranceDays: 2).Value;
        var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon(
            [new Coordinate(106, 10), new Coordinate(106.1, 10), new Coordinate(106.1, 10.1), new Coordinate(106, 10)]);
        var zone = Zone.Create(orchardId, "Field", polygon);
        var season = CropSeason.Create(zone.Id, varietyId, lifecycle.Id, baseline.Id, phase.Id,
            "Season", _start, baselineLifecycle: baseline, zone: zone).Value;
        Assert.That(season.ApplyCarePlan(baseline, _start, new Dictionary<Guid, DateOnly> { [action.Id] = _start }).IsSuccess, Is.True);
        var stage = season.Stages.Single();
        return (zone, season, stage, stage.ExpectedCares.Single());
    }

    private static CareTask MakeTask(CareTaskExecutionMethod method)
    {
        var (zone, season, stage, care) = Context();
        return CareTask.CreateRoutine(zone.MemberOrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone,
            _start, method, season, stage, care.Id, care, zone.Id, zone).Value;
    }

    [TestCase(true)]
    [TestCase(false)]
    public void JoinWorker_OnlyFirstWorkerCanJoin_OriginalInvitationStaysOpen(bool started)
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        var first = Worker.Create(task.MemberOrchardId, "First", "0900000001", _now).Value;
        var other = Worker.Create(task.MemberOrchardId, "Other", "0900000002", _now).Value;
        Assert.That(task.ActivateInvitation("synthetic", "synthetic").IsSuccess, Is.True);
        Assert.That(task.JoinWorker(first, _now).IsSuccess, Is.True);
        if (started)
        {
            Assert.That(task.Start(_now).IsSuccess, Is.True);
        }

        var conflict = task.JoinWorker(other, _now);
        Assert.That(conflict.IsFailure, Is.True);
        Assert.That(conflict.Error.Code, Is.EqualTo("WorkerPortal.TaskAlreadyAssigned"));
        Assert.That(task.AssignedWorkers.Single().WorkerId, Is.EqualTo(first.Id));
        Assert.That(task.IsInvitationActive, Is.True);
        Assert.That(task.JoinWorker(first, _now).IsFailure, Is.True);
        Assert.That(task.AssignedWorkers, Has.Count.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReportCompletion_HiredWithoutWorker_RefusesWithoutMutation(bool empty)
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        var revision = task.CompletionRevision;
        var result = task.ReportCompletion(_now, [Guid.NewGuid()], actingWorkerId: empty ? Guid.Empty : null);
        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.OnlyWorkerCanReportCompletion"));
            Assert.That(task.CurrentCompletion, Is.Null);
            Assert.That(task.CompletionRevision, Is.EqualTo(revision));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
        });
    }

    [Test]
    public void ReportCompletion_AfterRework_PreservesHistoryAndRequiresWorker()
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        var worker = Guid.NewGuid();
        var owner = Guid.NewGuid();
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now, [Guid.NewGuid()], "first", worker).IsSuccess, Is.True);
        Assert.That(task.RequestRework(owner, owner, "repeat", _now.AddMinutes(1)).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now.AddMinutes(2), [Guid.NewGuid()]).IsFailure, Is.True);
        Assert.That(task.ReportCompletion(_now.AddMinutes(3), [Guid.NewGuid()], "second", worker).IsSuccess, Is.True);
        Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(worker));
        Assert.That(task.CompletionHistory.Single().CompletionNotes, Is.EqualTo("first"));
    }

    [Test]
    public void ReportCompletion_Personal_AllowsOwner()
    {
        var task = MakeTask(CareTaskExecutionMethod.Personal);
        Assert.That(task.Start(_now).IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now, [Guid.NewGuid()]).IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.Null);
    }

    [Test]
    public void AddProgress_HiredWorker_PreservesIssueAndStarts()
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        var worker = Guid.NewGuid();
        Assert.That(task.AddProgress(worker, _now, " need input ", ProgressIssue.MaterialShortage).IsSuccess, Is.True);
        var entry = task.ProgressUpdates.Single();
        Assert.That(entry.WorkerId, Is.EqualTo(worker));
        Assert.That(entry.Note, Is.EqualTo("need input"));
        Assert.That(entry.IssueFlag, Is.EqualTo(ProgressIssue.MaterialShortage));
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.InProgress));
    }

    [Test]
    public void Verify_AfterWorkerReport_OnlyOwnerCanVerifyOnce()
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        var worker = Guid.NewGuid();
        var owner = Guid.NewGuid();
        Assert.That(task.AddProgress(worker, _now, "started").IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now, [Guid.NewGuid()], "report", worker).IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(task.VerifiedAt, Is.Null);
        Assert.That(task.Verify(worker, owner, _now).Error.Code, Is.EqualTo("CareTask.OnlyOwnerCanVerify"));
        Assert.That(task.RequestRework(worker, owner, "repeat", _now).IsFailure, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        Assert.That(task.Verify(owner, owner, _now.AddMinutes(1)).IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
        Assert.That(task.VerifiedByUserId, Is.EqualTo(owner));
        Assert.That(task.CurrentCompletion!.CompletedByWorkerId, Is.EqualTo(worker));
        Assert.That(task.Verify(owner, owner, _now.AddMinutes(2)).IsFailure, Is.True);
    }
}
