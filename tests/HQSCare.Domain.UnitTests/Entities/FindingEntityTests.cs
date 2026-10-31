using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class FindingEntityTests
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
    public void Create_WithValidParameters_ShouldInitializeWithOpenMonitoringStatus()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));

        var result = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            description: "Phat hien sau bo la tren dien rong",
            notes: "Can chu y xu ly",
            affectedZoneId: zone.Id,
            affectedZone: zone);

        Assert.That(result.IsSuccess, Is.True);
        var finding = result.Value;

        Assert.Multiple(() =>
        {
            Assert.That(finding.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(finding.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(finding.RecordedDate, Is.EqualTo(_today));
            Assert.That(finding.AffectedScope, Is.EqualTo(InspectionScope.Zone));
            Assert.That(finding.AffectedZoneId, Is.EqualTo(zone.Id));
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(finding.ResolvedDate, Is.Null);
            Assert.That(finding.Observations, Is.Empty);
        });
    }

    [Test]
    public void Create_WithEmptyDescription_ShouldReturnObservationRequiredError()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        var result = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            description: "   ",
            affectedZoneId: zoneId);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(FindingErrors.ObservationRequired));
    }

    [Test]
    public void Create_WithCrossOrchardTarget_ShouldReturnCrossOrchardTargetError()
    {
        var orchardA = Guid.NewGuid();
        var orchardB = Guid.NewGuid();
        var zoneB = Zone.Create(orchardB, "ZB", "Khu B", CreatePolygon(106, 10, 106.1, 10.1));

        var result = Finding.Create(
            orchardA,
            _today,
            InspectionScope.Zone,
            description: "Sau benh",
            affectedZoneId: zoneB.Id,
            affectedZone: zoneB);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(FindingErrors.CrossOrchardTarget));
    }

    [Test]
    public void Lifecycle_OpenToUnderTreatmentToResolved_ShouldTransitionCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Z01", "Khu 1", CreatePolygon(106, 10, 106.1, 10.1));
        var findingResult = Finding.Create(
            orchardId,
            _today,
            InspectionScope.Zone,
            description: "Nam la",
            affectedZoneId: zone.Id,
            affectedZone: zone);
        Assert.That(findingResult.IsSuccess, Is.True);
        var finding = findingResult.Value;

        Assert.That(finding.Status, Is.EqualTo(FindingStatus.OpenMonitoring));

        // Mark UnderTreatment
        var treatResult = finding.MarkUnderTreatment();
        Assert.That(treatResult.IsSuccess, Is.True);
        Assert.That(finding.Status, Is.EqualTo(FindingStatus.UnderTreatment));

        // Add observation
        var obsResult = finding.AddObservation(_today.AddDays(1), "Trieu chung giam sau khi phun thuoc");
        Assert.That(obsResult.IsSuccess, Is.True);
        Assert.That(finding.Observations, Has.Count.EqualTo(1));

        // Resolve
        var resolveResult = finding.Resolve(_today.AddDays(2), "Da het hoan toan benh nam");
        Assert.That(resolveResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(finding.Status, Is.EqualTo(FindingStatus.Resolved));
            Assert.That(finding.ResolvedDate, Is.EqualTo(_today.AddDays(2)));
            Assert.That(finding.Observations, Has.Count.EqualTo(2));
        });

        // After resolved, further actions must fail
        var secondResolve = finding.Resolve(_today.AddDays(3));
        Assert.That(secondResolve.IsFailure, Is.True);
        Assert.That(secondResolve.Error, Is.EqualTo(FindingErrors.AlreadyResolved));

        var furtherObs = finding.AddObservation(_today.AddDays(3), "Them ghi chu");
        Assert.That(furtherObs.IsFailure, Is.True);
        Assert.That(furtherObs.Error, Is.EqualTo(FindingErrors.AlreadyResolved));
    }
}
