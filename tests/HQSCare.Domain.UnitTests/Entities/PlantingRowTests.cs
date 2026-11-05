using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class PlantingRowTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory Srid3857Factory = new(new PrecisionModel(), 3857);

    [Test]
    public void PlantingRow_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        var row = PlantingRow.Create(zoneId, "  row-01  ", "  Hàng cây 1  ", line);

        Assert.Multiple(() =>
        {
            Assert.That(row.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(row.ZoneId, Is.EqualTo(zoneId));
            Assert.That(row.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(row.RowName, Is.EqualTo("Hàng cây 1"));
            Assert.That(row.RowLineGeometry, Is.EqualTo(line));
            Assert.That(row.Positions, Is.Empty);
        });
    }

    [Test]
    public void PlantingRow_Create_WithEmptyZoneId_ShouldThrowArgumentException()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        Assert.Throws<ArgumentException>(() =>
            PlantingRow.Create(Guid.Empty, "ROW-01", "Hàng 1", line));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void PlantingRow_Create_WithInvalidCode_ShouldThrowArgumentException(string? invalidCode)
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        Assert.Catch<ArgumentException>(() =>
            PlantingRow.Create(zoneId, invalidCode!, "Hàng 1", line));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void PlantingRow_Create_WithInvalidName_ShouldThrowArgumentException(string? invalidName)
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        Assert.Catch<ArgumentException>(() =>
            PlantingRow.Create(zoneId, "ROW-01", invalidName!, line));
    }

    [Test]
    public void PlantingRow_Create_WithRowCodeExceeding50Chars_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var longCode = new string('A', 51);

        Assert.Throws<ArgumentException>(() =>
            PlantingRow.Create(zoneId, longCode, "Hàng 1", line));
    }

    [Test]
    public void PlantingRow_Create_WithRowNameExceeding100Chars_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var longName = new string('B', 101);

        Assert.Throws<ArgumentException>(() =>
            PlantingRow.Create(zoneId, "ROW-01", longName, line));
    }

    [Test]
    public void PlantingRow_Create_WithNullLine_ShouldThrowArgumentNullException()
    {
        var zoneId = Guid.NewGuid();

        Assert.Throws<ArgumentNullException>(() =>
            PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", null!));
    }

    [Test]
    public void PlantingRow_Create_WithInvalidSrid_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var line3857 = Srid3857Factory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        Assert.Throws<ArgumentException>(() =>
            PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line3857));
    }

    [Test]
    public void PlantingRow_Create_WithEmptyLine_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var emptyLine = GeometryFactory.CreateLineString([]);

        Assert.Throws<ArgumentException>(() =>
            PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", emptyLine));
    }

    [Test]
    public void PlantingRow_UpdateDetails_WithValidName_ShouldUpdateCorrectly()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng cũ", line);

        row.UpdateDetails("  Hàng mới cập nhật  ");

        Assert.That(row.RowName, Is.EqualTo("Hàng mới cập nhật"));
    }

    [Test]
    public void PlantingRow_UpdateGeometry_WithValidGeometry_ShouldSucceed()
    {
        var zoneId = Guid.NewGuid();
        var oldLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var newLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", oldLine);

        var result = row.UpdateGeometry(newLine);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(row.RowLineGeometry, Is.EqualTo(newLine));
        });
    }

    [Test]
    public void PlantingRow_UpdateGeometry_WithInvalidSrid_ShouldFail()
    {
        var zoneId = Guid.NewGuid();
        var oldLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var line3857 = Srid3857Factory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", oldLine);

        var result = row.UpdateGeometry(line3857);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.InvalidSrid));
        });
    }

    [Test]
    public void PlantingRow_ValidateWithinZone_WhenInside_ShouldSucceed()
    {
        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.78, 10.08)
        ]);

        var result = PlantingRow.ValidateWithinZone(rowLine, zonePolygon);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void PlantingRow_ValidateWithinZone_WhenOutside_ShouldFail()
    {
        var zoneCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);

        var rowLine = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.85, 10.15) // extends outside
        ]);

        var result = PlantingRow.ValidateWithinZone(rowLine, zonePolygon);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
        });
    }

    [Test]
    public void PlantingRow_CanDelete_WhenEmpty_ShouldSucceed()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line);

        var result = row.CanDelete();

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void PlantingRow_CanDelete_WhenHasPositions_ShouldFail()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line);

        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));
        var position = PlantPosition.Create(row.Id, 1, point);
        row.AddPosition(position);

        var result = row.CanDelete();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions));
        });
    }

    [Test]
    public void PlantingRow_ParameterlessConstructor_AndZoneProperty_ShouldWork()
    {
        var ctor = typeof(PlantingRow).GetConstructor(
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
            null,
            Type.EmptyTypes,
            null);

        var instance = (PlantingRow)ctor!.Invoke(null);

        Assert.Multiple(() =>
        {
            Assert.That(instance, Is.Not.Null);
            Assert.That(instance.Zone, Is.Null);
            Assert.That(instance.Positions, Is.Empty);
            Assert.That(instance.RowCode, Is.Empty);
            Assert.That(instance.RowName, Is.Empty);
            Assert.That(instance.RowVersion, Is.Empty);
        });
    }

    [Test]
    public void PlantingRow_UpdateGeometry_WithInvalidOrEmptyGeometry_ShouldReturnInvalidGeometry()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line);

        var emptyLine = GeometryFactory.CreateLineString([]);
        var result = row.UpdateGeometry(emptyLine);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));
        });
    }

    [Test]
    public void PlantingRow_UpdateDetails_WithExceedingLength_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line);

        Assert.Throws<ArgumentException>(() => row.UpdateDetails(new string('X', 101)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void PlantingRow_UpdateDetails_WithNullOrWhiteSpace_ShouldThrowArgumentException(string? invalidName)
    {
        var zoneId = Guid.NewGuid();
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var row = PlantingRow.Create(zoneId, "ROW-01", "Hàng 1", line);

        Assert.Catch<ArgumentException>(() => row.UpdateDetails(invalidName!));
    }
}
