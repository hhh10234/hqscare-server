using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class HiredTaskStockTests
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

    [Test]
    public void Verify_WorkerTask_ConsumesOnlyOnOwnerAcceptance()
    {
        var task = MakeTask(CareTaskExecutionMethod.Worker);
        var worker = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var item = InventoryItem.CreateConsumableMaterial(task.MemberOrchardId, "Material", Guid.NewGuid()).Value;
        Assert.That(item.RecordStockReceipt(100m, 10000m, _now).IsSuccess, Is.True);
        Assert.That(task.AddPlannedResource(item, 20m, _now).IsSuccess, Is.True);
        Assert.That(task.AddProgress(worker, _now, "started").IsSuccess, Is.True);
        Assert.That(task.ReportCompletion(_now, [Guid.NewGuid()], "report", worker).IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
        var used = TaskResourceVerificationInput.ForMaterial(item, actualQuantityUsed: 15m);
        Assert.That(task.Verify(worker, owner, _now, [used]).IsFailure, Is.True);
        Assert.That(item.OnHandQuantity, Is.EqualTo(100m));
        Assert.That(item.ReservedQuantity, Is.EqualTo(20m));
        Assert.That(task.Verify(owner, owner, _now.AddMinutes(1), [used]).IsSuccess, Is.True);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Verified));
        Assert.That(task.Verify(owner, owner, _now.AddMinutes(2), [used]).IsFailure, Is.True);
        Assert.That(item.OnHandQuantity, Is.EqualTo(85m));
        Assert.That(item.ReservedQuantity, Is.Zero);
    }
}
