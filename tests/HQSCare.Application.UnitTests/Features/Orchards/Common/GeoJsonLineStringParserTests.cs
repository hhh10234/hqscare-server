using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards.Common;

[TestFixture]
public class GeoJsonLineStringParserTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    [Test]
    public void TryParseLineString_WhenValidLineString_ShouldReturnTrueAndLineString()
    {
        var dto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02],
                [105.74, 10.04]
            ]);

        var success = GeoJsonLineStringParser.TryParseLineString(dto, out var line, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.True);
            Assert.That(line, Is.Not.Null);
            Assert.That(line!.SRID, Is.EqualTo(4326));
            Assert.That(line.NumPoints, Is.EqualTo(2));
            Assert.That(error, Is.Null);
        });
    }

    [Test]
    public void TryParseLineString_WhenNullDto_ShouldReturnFalse()
    {
        var success = GeoJsonLineStringParser.TryParseLineString(null, out var line, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(line, Is.Null);
            Assert.That(error, Is.Not.Null);
        });
    }

    [TestCase("linestring")]
    [TestCase("Polygon")]
    [TestCase("")]
    public void TryParseLineString_WhenInvalidType_ShouldReturnFalse(string type)
    {
        var dto = new GeoJsonLineStringDto(
            type,
            [
                [105.72, 10.02],
                [105.74, 10.04]
            ]);

        var success = GeoJsonLineStringParser.TryParseLineString(dto, out var line, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(line, Is.Null);
            Assert.That(error, Is.Not.Null);
        });
    }

    [Test]
    public void TryParseLineString_WhenFewerThanTwoPoints_ShouldReturnFalse()
    {
        var dto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02]
            ]);

        var success = GeoJsonLineStringParser.TryParseLineString(dto, out var line, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(line, Is.Null);
            Assert.That(error, Does.Contain("at least 2"));
        });
    }

    [TestCase(-180.1, 10.0)]
    [TestCase(180.1, 10.0)]
    [TestCase(105.0, -90.1)]
    [TestCase(105.0, 90.1)]
    public void TryParseLineString_WhenCoordinatesOutOfRange_ShouldReturnFalse(double lon, double lat)
    {
        var dto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02],
                [lon, lat]
            ]);

        var success = GeoJsonLineStringParser.TryParseLineString(dto, out var line, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(line, Is.Null);
            Assert.That(error, Does.Contain("out of range"));
        });
    }

    [Test]
    public void FromLineString_WhenValidLineString_ShouldMapToDtoCorrectly()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.74, 10.04)
        ]);

        var dto = GeoJsonLineStringParser.FromLineString(line);

        Assert.That(dto, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dto!.Type, Is.EqualTo("LineString"));
            Assert.That(dto.Coordinates, Has.Length.EqualTo(3));
            Assert.That(dto.Coordinates[0][0], Is.EqualTo(105.72));
            Assert.That(dto.Coordinates[0][1], Is.EqualTo(10.02));
            Assert.That(dto.Coordinates[2][0], Is.EqualTo(105.74));
            Assert.That(dto.Coordinates[2][1], Is.EqualTo(10.04));
        });
    }

    [Test]
    public void IsValidGeoJson_WhenValid_ShouldReturnTrue()
    {
        var dto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72, 10.02],
                [105.74, 10.04]
            ]);

        Assert.That(GeoJsonLineStringParser.IsValidGeoJson(dto), Is.True);
    }

    [Test]
    public void IsValidGeoJson_WhenInvalid_ShouldReturnFalse()
    {
        var dto = new GeoJsonLineStringDto("Invalid", []);
        Assert.That(GeoJsonLineStringParser.IsValidGeoJson(dto), Is.False);
    }
}
