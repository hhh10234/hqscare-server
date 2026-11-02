using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards.Common;

[TestFixture]
public class GeoJsonPolygonParserTests
{
    [Test]
    public void TryParsePolygon_WhenValidPolygon_ShouldReturnTrueAndPolygon()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ]
            ]);

        var success = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.True);
            Assert.That(polygon, Is.Not.Null);
            Assert.That(polygon!.SRID, Is.EqualTo(4326));
            Assert.That(error, Is.Null);
        });
    }

    [Test]
    public void TryParsePolygon_WhenNullDto_ShouldReturnFalse()
    {
        var success = GeoJsonPolygonParser.TryParsePolygon(null, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(polygon, Is.Null);
            Assert.That(error, Is.Not.Null);
        });
    }

    [Test]
    public void TryParsePolygon_WhenSelfIntersectingPolygon_ShouldReturnFalse()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [0.0, 0.0],
                    [1.0, 1.0],
                    [0.0, 1.0],
                    [1.0, 0.0],
                    [0.0, 0.0]
                ]
            ]);

        var success = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(polygon, Is.Null);
            Assert.That(error, Does.Contain("invalid"));
        });
    }

    [Test]
    public void IsValidGeoJson_WhenSelfIntersectingPolygon_ShouldReturnFalse()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [0.0, 0.0],
                    [1.0, 1.0],
                    [0.0, 1.0],
                    [1.0, 0.0],
                    [0.0, 0.0]
                ]
            ]);

        var isValid = GeoJsonPolygonParser.IsValidGeoJson(dto);

        Assert.That(isValid, Is.False);
    }

    [TestCase("polygon")]
    [TestCase("")]
    [TestCase("POLYGON")]
    public void IsValidGeoJson_WhenTypeNotExactPolygon_ShouldReturnFalse(string type)
    {
        var dto = new GeoJsonPolygonDto(
            type,
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ]
            ]);

        var isValid = GeoJsonPolygonParser.IsValidGeoJson(dto);

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void TryParsePolygon_WhenTypeNotPolygon_ShouldReturnFalse()
    {
        var dto = new GeoJsonPolygonDto("MultiPolygon", []);
        var success = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(polygon, Is.Null);
            Assert.That(error, Does.Contain("type"));
        });
    }

    [Test]
    public void TryParsePolygon_WhenRingNotClosed_ShouldReturnFalse()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10]
                    // not closed
                ]
            ]);

        var success = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(polygon, Is.Null);
            Assert.That(error, Does.Contain("closed"));
        });
    }

    [Test]
    public void TryParsePolygon_WhenCoordsOutOfRange_ShouldReturnFalse()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [185.00, 10.00], // lon > 180
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [185.00, 10.00]
                ]
            ]);

        var success = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(success, Is.False);
            Assert.That(polygon, Is.Null);
            Assert.That(error, Does.Contain("Longitude"));
        });
    }

    [Test]
    public void ToGeoJson_WhenValidPolygon_ShouldSerializeCorrectly()
    {
        var dto = new GeoJsonPolygonDto(
            "Polygon",
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ]
            ]);

        var parseOk = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out _);
        Assert.That(parseOk, Is.True);
        var serialized = GeoJsonPolygonParser.ToGeoJson(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(serialized, Is.Not.Null);
            Assert.That(serialized!.Type, Is.EqualTo("Polygon"));
            Assert.That(serialized.Coordinates.Length, Is.EqualTo(1));
            Assert.That(serialized.Coordinates[0].Length, Is.EqualTo(5));
        });
    }
}
