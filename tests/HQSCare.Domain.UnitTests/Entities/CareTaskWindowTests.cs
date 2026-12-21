using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class CareTaskWindowTests
{
    private static readonly DateOnly _start = new(2026, 12, 31);
    private const string Outside = "CareTask.ExecutionDateOutsideDueWindow";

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

    [TestCase(-1, false)]
    [TestCase(0, true)]
    [TestCase(1, true)]
    [TestCase(2, true)]
    [TestCase(3, false)]
    public void LinkedTask_AllPathsRespectInclusiveWindow(int offset, bool allowed)
    {
        var (zone, season, stage, care) = Context();
        var date = _start.AddDays(offset);
        var today = _start.AddDays(-3);
        var task = CareTask.CreatePendingScheduling(zone.MemberOrchardId, season.Id, stage, care).Value;
        var schedule = task.Schedule(season, stage, care, date, today, CareTaskTargetScope.Zone,
            CareTaskExecutionMethod.Personal, zone.Id, zone);
        var create = CareTask.CreateRoutine(zone.MemberOrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, date,
            cropSeason: season, cropSeasonStage: stage, expectedCareId: care.Id, expectedCare: care, targetZoneId: zone.Id, targetZone: zone);
        var ready = CareTask.CreateRoutine(zone.MemberOrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, _start,
            cropSeason: season, cropSeasonStage: stage, expectedCareId: care.Id, expectedCare: care, targetZoneId: zone.Id, targetZone: zone).Value;
        var changed = ready.Reschedule(date, today);
        Assert.Multiple(() =>
        {
            Assert.That(schedule.IsSuccess, Is.EqualTo(allowed));
            Assert.That(create.IsSuccess, Is.EqualTo(allowed));
            Assert.That(changed.IsSuccess, Is.EqualTo(allowed));
            Assert.That(ready.ExecutionDate, Is.EqualTo(allowed ? date : _start));
            if (!allowed)
            {
                Assert.That(schedule.Error.Code, Is.EqualTo(Outside));
                Assert.That(create.Error.Code, Is.EqualTo(Outside));
                Assert.That(changed.Error.Code, Is.EqualTo(Outside));
                Assert.That(task.ExecutionDate, Is.Null);
                Assert.That(task.Status, Is.EqualTo(CareTaskStatus.PendingScheduling));
            }
        });
    }

    [Test]
    public void Schedule_ExpiredWindowAndStaleOccurrence_DoNotChangeTask()
    {
        var (zone, season, stage, care) = Context();
        var task = CareTask.CreatePendingScheduling(zone.MemberOrchardId, season.Id, stage, care).Value;
        var today = _start.AddDays(3);
        var past = task.Schedule(season, stage, care, _start, today, CareTaskTargetScope.Zone, CareTaskExecutionMethod.Personal, zone.Id, zone);
        Assert.That(past.Error, Is.EqualTo(CareTaskErrors.PastExecutionDateNotAllowed));
        var late = task.Schedule(season, stage, care, today, today, CareTaskTargetScope.Zone, CareTaskExecutionMethod.Personal, zone.Id, zone);
        Assert.That(late.Error.Code, Is.EqualTo(Outside));
        Assert.That(task.ExecutionDate, Is.Null);
        care.UpdateDate(today, 0);
        Assert.That(task.Schedule(season, stage, care, today, today, CareTaskTargetScope.Zone, CareTaskExecutionMethod.Personal, zone.Id, zone).IsSuccess, Is.True);
        Assert.That(task.Reschedule(today.AddDays(1), today).Error.Code, Is.EqualTo(Outside));
        care.AdvanceRecurringCycle(today.AddDays(7), 2);
        Assert.That(task.Reschedule(today.AddDays(7), today).Error.Code, Is.EqualTo(Outside));
        Assert.That(task.ExecutionDate, Is.EqualTo(today));
    }

    [Test]
    public void IndependentRoutine_StillAllowsRescheduling()
    {
        var (zone, season, stage, _) = Context();
        var task = CareTask.CreateRoutine(zone.MemberOrchardId, season.Id, stage.Id, CareTaskTargetScope.Zone, _start,
            cropSeason: season, cropSeasonStage: stage, targetZoneId: zone.Id, targetZone: zone).Value;
        Assert.That(task.Reschedule(_start.AddDays(7), _start).IsSuccess, Is.True);
    }
}
