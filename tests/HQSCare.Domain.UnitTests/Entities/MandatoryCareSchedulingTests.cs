using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class MandatoryCareSchedulingTests
{
    [Test]
    public void PendingMandatoryTask_RequiresSchedulingBeforeStart_AndRetainsItsIdentity()
    {
        var today = new DateOnly(2026, 12, 6);
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var baseline = VarietyLifecycle.Create(orchardId, varietyId, today, 1).Value;
        var lifecycleStage = baseline.AddLifecycleStage(1, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(1, "Wet season").Value;
        var mandatory = seasonalStage.AddCareAction("Irrigation", CareActionRecurrence.Recurring, 7, null,
            enforcementLevel: CareEnforcementLevel.Mandatory).Value;
        var recommended = seasonalStage.AddCareAction("Scouting", CareActionRecurrence.Recurring, 7, null).Value;

        var geometryFactory = new GeometryFactory(new PrecisionModel(), 4326);
        var polygon = geometryFactory.CreatePolygon(
        [
            new Coordinate(106.0, 10.0),
            new Coordinate(106.1, 10.0),
            new Coordinate(106.1, 10.1),
            new Coordinate(106.0, 10.1),
            new Coordinate(106.0, 10.0)
        ]);
        var zone = Zone.Create(orchardId, "Wet season field", polygon);
        var season = CropSeason.Create(zone.Id, varietyId, lifecycleStage.Id, baseline.Id, seasonalStage.Id,
            "Wet season 2026", today, baselineLifecycle: baseline, zone: zone).Value;
        Assert.That(season.ApplyCarePlan(baseline, today).IsSuccess, Is.True);
        var stage = season.Stages.Single();
        var mandatoryCare = stage.ExpectedCares.Single(care => care.CareActionId == mandatory.Id);
        var recommendedCare = stage.ExpectedCares.Single(care => care.CareActionId == recommended.Id);

        Assert.That(CareTask.CreatePendingScheduling(orchardId, season.Id, stage, recommendedCare).Error,
            Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        var created = CareTask.CreatePendingScheduling(orchardId, season.Id, stage, mandatoryCare);
        Assert.That(created.IsSuccess, Is.True);
        var task = created.Value;
        var id = task.Id;
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.FromHours(7));
        Assert.Multiple(() =>
        {
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.PendingScheduling));
            Assert.That(task.ExpectedCareOccurrenceNumber, Is.EqualTo(mandatoryCare.OccurrenceNumber));
            Assert.That(task.ExecutionDate, Is.Null);
            Assert.That(task.TargetScope, Is.Null);
            Assert.That(task.ExecutionMethod, Is.Null);
            Assert.That(task.Start(now).Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        });

        var arranged = task.Schedule(season, stage, mandatoryCare, today, today, CareTaskTargetScope.Zone,
            CareTaskExecutionMethod.Personal, targetZoneId: zone.Id, targetZone: zone);
        Assert.That(arranged.IsSuccess, Is.True);
        var repeated = task.Schedule(season, stage, mandatoryCare, today.AddDays(1), today, CareTaskTargetScope.Zone,
            CareTaskExecutionMethod.Personal, targetZoneId: zone.Id, targetZone: zone);
        Assert.Multiple(() =>
        {
            Assert.That(task.Id, Is.EqualTo(id));
            Assert.That(task.ExecutionDate, Is.EqualTo(today));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(repeated.Error, Is.EqualTo(CareTaskErrors.InvalidStatusTransition));
        });
        Assert.That(task.Start(now).IsSuccess, Is.True);
    }
}
