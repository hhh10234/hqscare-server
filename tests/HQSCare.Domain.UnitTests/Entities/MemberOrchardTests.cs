using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class MemberOrchardTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory Srid3857Factory = new(new PrecisionModel(), 3857);

    [Test]
    public void MemberOrchard_Create_WithValidParameters_ShouldInitializeCorrectlyWithoutBoundary()
    {
        // Act
        var orchard = MemberOrchard.Create(
            "  vo-001  ",
            "  Vườn Cam Ông Ba  ",
            "  Ấp 1, Xã Quới Sơn, Huyện Châu Thành, Bến Tre  ",
            approximateArea: 15000.5000m,
            contactInformation: "  0901234567  ");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(orchard.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(orchard.OrchardCode, Is.EqualTo("VO-001"));
            Assert.That(orchard.OrchardName, Is.EqualTo("Vườn Cam Ông Ba"));
            Assert.That(orchard.Address, Is.EqualTo("Ấp 1, Xã Quới Sơn, Huyện Châu Thành, Bến Tre"));
            Assert.That(orchard.ApproximateArea, Is.EqualTo(15000.5000m));
            Assert.That(orchard.ContactInformation, Is.EqualTo("0901234567"));
            Assert.That(orchard.Boundary, Is.Null, "Registration must not accept boundary per UC-010/GBR-03");
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
            Assert.That(orchard.OwnerId, Is.Null);
        });
    }

    [Test]
    public void MemberOrchard_AssignOwner_OnceAssigned_CannotReassignOrRemoveOwner()
    {
        // Arrange
        var orchard = MemberOrchard.Create("VO-002", "Vườn Bưởi", "Bến Tre");
        var owner1 = Guid.NewGuid();
        var owner2 = Guid.NewGuid();

        // Act 1: First assignment succeeds
        var result1 = orchard.AssignOwner(owner1);
        Assert.Multiple(() =>
        {
            Assert.That(result1.IsSuccess, Is.True);
            Assert.That(orchard.OwnerId, Is.EqualTo(owner1));
        });

        // Act 2: Same owner re-assignment succeeds idempotently
        var resultSame = orchard.AssignOwner(owner1);
        Assert.That(resultSame.IsSuccess, Is.True);

        // Act 3: Different owner assignment fails per GBR-12
        var resultDifferent = orchard.AssignOwner(owner2);
        Assert.Multiple(() =>
        {
            Assert.That(resultDifferent.IsFailure, Is.True);
            Assert.That(resultDifferent.Error.Code, Is.EqualTo(MemberOrchardErrors.AlreadyHasOwner.Code));
            Assert.That(orchard.OwnerId, Is.EqualTo(owner1), "OwnerId must remain unchanged");
        });
    }

    [Test]
    public void MemberOrchard_AssignOwner_WithEmptyGuid_ShouldReturnFailure()
    {
        var orchard = MemberOrchard.Create("VO-003", "Vườn Xoài", "Tiền Giang");
        var result = orchard.AssignOwner(Guid.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.InvalidOwnerId.Code));
        });
    }

    [Test]
    public void MemberOrchard_UpdateBoundary_WithValidPolygon_ShouldSucceed()
    {
        var orchard = MemberOrchard.Create("VO-004", "Vườn Sầu Riêng", "Vĩnh Long");
        var coordinates = new[]
        {
            new Coordinate(105.78, 10.03),
            new Coordinate(105.79, 10.03),
            new Coordinate(105.79, 10.04),
            new Coordinate(105.78, 10.04),
            new Coordinate(105.78, 10.03)
        };
        var polygon = GeometryFactory.CreatePolygon(coordinates);

        var result = orchard.UpdateBoundary(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(orchard.Boundary, Is.EqualTo(polygon));
        });
    }

    [Test]
    public void MemberOrchard_UpdateBoundary_WithWrongSrid_ShouldReturnFailure()
    {
        var orchard = MemberOrchard.Create("VO-005", "Vườn Mít", "Hậu Giang");
        var coordinates = new[]
        {
            new Coordinate(105.78, 10.03),
            new Coordinate(105.79, 10.03),
            new Coordinate(105.79, 10.04),
            new Coordinate(105.78, 10.04),
            new Coordinate(105.78, 10.03)
        };
        var polygon3857 = Srid3857Factory.CreatePolygon(coordinates);

        var result = orchard.UpdateBoundary(polygon3857);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.InvalidBoundarySrid.Code));
            Assert.That(orchard.Boundary, Is.Null);
        });
    }

    [Test]
    public void MemberOrchard_StatusLifecycle_DeactivateWithReasonAndActivateWithoutReason_ValidatesState()
    {
        var orchard = MemberOrchard.Create("VO-006", "Vườn Chanh", "Long An");

        // Reason required
        var emptyReasonResult = orchard.Deactivate("   ");
        Assert.Multiple(() =>
        {
            Assert.That(emptyReasonResult.IsFailure, Is.True);
            Assert.That(emptyReasonResult.Error.Code, Is.EqualTo(MemberOrchardErrors.ReasonRequired.Code));
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
        });

        // Deactivate success
        var deactResult = orchard.Deactivate("Seasonal winter pause");
        Assert.Multiple(() =>
        {
            Assert.That(deactResult.IsSuccess, Is.True);
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Inactive));
        });

        // Already inactive
        var alreadyInactiveResult = orchard.Deactivate("Maintenance");
        Assert.Multiple(() =>
        {
            Assert.That(alreadyInactiveResult.IsFailure, Is.True);
            Assert.That(alreadyInactiveResult.Error.Code, Is.EqualTo(MemberOrchardErrors.AlreadyInactive.Code));
        });

        // Activate success
        var actResult = orchard.Activate("Resuming spring season");
        Assert.Multiple(() =>
        {
            Assert.That(actResult.IsSuccess, Is.True);
            Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
        });

        // Already active
        var alreadyActiveResult = orchard.Activate();
        Assert.Multiple(() =>
        {
            Assert.That(alreadyActiveResult.IsFailure, Is.True);
            Assert.That(alreadyActiveResult.Error.Code, Is.EqualTo(MemberOrchardErrors.AlreadyActive.Code));
        });
    }

    [Test]
    public void MemberOrchard_Create_WithNegativeArea_ShouldThrowArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MemberOrchard.Create("VO-007", "Vườn Chôm Chôm", "Đồng Tháp", approximateArea: -10m));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Deactivate_WhenReasonMissing_ReturnsFailureAndPreservesStatus(string? reason)
    {
        var orchard = MemberOrchard.Create("REASON", "Orchard", "Address");

        var result = orchard.Deactivate(reason);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.ReasonRequired));
        Assert.That(orchard.Status, Is.EqualTo(OrchardStatus.Active));
    }

    [Test]
    public void MemberOrchard_UpdateBoundary_WhenInactive_ShouldReturnBoundaryRequiresActiveOrchard()
    {
        var orchard = MemberOrchard.Create("VO-008", "Vườn Cam", "Bến Tre");
        orchard.Deactivate("Temporarily closed");

        var coords = new[]
        {
            new Coordinate(105.78, 10.03),
            new Coordinate(105.79, 10.03),
            new Coordinate(105.79, 10.04),
            new Coordinate(105.78, 10.04),
            new Coordinate(105.78, 10.03)
        };
        var polygon = _geometryFactory.CreatePolygon(coords);

        var result = orchard.UpdateBoundary(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard.Code));
        });
    }

    [Test]
    public void MemberOrchard_ValidateCoversAllZones_WhenAllZonesInside_ShouldReturnSuccess()
    {
        var outerCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = _geometryFactory.CreatePolygon(outerCoords);

        var zoneCoords = new[]
        {
            new Coordinate(105.72, 10.02),
            new Coordinate(105.75, 10.02),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.72, 10.05),
            new Coordinate(105.72, 10.02)
        };
        var zonePolygon = _geometryFactory.CreatePolygon(zoneCoords);

        var result = MemberOrchard.ValidateCoversAllZones(boundary, [zonePolygon]);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void MemberOrchard_ValidateCoversAllZones_WhenZoneExtendsOutside_ShouldReturnZonesOutsideCorrectedBoundary()
    {
        var outerCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = _geometryFactory.CreatePolygon(outerCoords);

        var outsideZoneCoords = new[]
        {
            new Coordinate(105.75, 10.05),
            new Coordinate(105.85, 10.05), // extends past 105.80
            new Coordinate(105.85, 10.15),
            new Coordinate(105.75, 10.15),
            new Coordinate(105.75, 10.05)
        };
        var outsideZonePolygon = _geometryFactory.CreatePolygon(outsideZoneCoords);

        var result = MemberOrchard.ValidateCoversAllZones(boundary, [outsideZonePolygon]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.ZonesOutsideCorrectedBoundary.Code));
        });
    }
}
