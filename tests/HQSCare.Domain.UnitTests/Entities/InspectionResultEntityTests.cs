using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class InspectionResultEntityTests
{
    private static readonly DateOnly _today = new(2026, 10, 25);
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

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

    [Test]
    public void Create_WithZoneScope_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));

        var result = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetZoneId: zone.Id,
            targetZone: zone,
            notes: "Kiem tra dinh ky vuon");

        Assert.That(result.IsSuccess, Is.True);
        var inspection = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(inspection.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(inspection.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(inspection.InspectionDate, Is.EqualTo(_today));
            Assert.That(inspection.Scope, Is.EqualTo(InspectionScope.Zone));
            Assert.That(inspection.TargetZoneId, Is.EqualTo(zone.Id));
            Assert.That(inspection.TargetRowId, Is.Null);
            Assert.That(inspection.TargetPlantId, Is.Null);
            Assert.That(inspection.Result, Is.EqualTo(InspectionOutcome.NoAbnormality));
            Assert.That(inspection.Notes, Is.EqualTo("Kiem tra dinh ky vuon"));
        });
    }

    [Test]
    public void Create_WithFutureDate_ShouldReturnFutureDateNotAllowedError()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var result = InspectionResult.Create(
            orchardId,
            _today.AddDays(1),
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetZoneId: zoneId);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InspectionResultErrors.FutureDateNotAllowed));
    }

    [Test]
    public void Create_WithInvalidScope_OrMismatchedTargets_ShouldReturnInvalidScopeError()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();

        // Zone scope without targetZoneId
        var noTarget = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today);
        Assert.That(noTarget.IsFailure, Is.True);
        Assert.That(noTarget.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));

        // Zone scope with both ZoneId and RowId
        var multipleTargets = InspectionResult.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.NoAbnormality,
            todayInVietnam: _today,
            targetZoneId: zoneId,
            targetRowId: rowId);
        Assert.That(multipleTargets.IsFailure, Is.True);
        Assert.That(multipleTargets.Error, Is.EqualTo(InspectionResultErrors.InvalidScope));
    }

    [Test]
    public void Create_WithCrossOrchardTarget_ShouldReturnCrossOrchardTargetError()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var zoneB = Zone.Create(orchardB, "ZB", "Khu B", CreatePolygon(106, 10, 106.1, 10.1));

        var result = InspectionResult.Create(
            orchardA,
            _today,
            InspectionScope.Zone,
            InspectionOutcome.AbnormalityFound,
            todayInVietnam: _today,
            targetZoneId: zoneB.Id,
            targetZone: zoneB);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InspectionResultErrors.CrossOrchardTarget));
    }
}
