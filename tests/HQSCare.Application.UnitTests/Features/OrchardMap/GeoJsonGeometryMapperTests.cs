using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.UnitTests.Features.OrchardMap;

[TestFixture]
public class GeoJsonGeometryMapperTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    [Test]
    public void ToGeoJson_Polygon_ReturnsExteriorRingAsLongitudeLatitudePairs()
    {
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.12, 10.34),
            new Coordinate(106.56, 10.34),
            new Coordinate(106.56, 10.78),
            new Coordinate(106.12, 10.78),
            new Coordinate(106.12, 10.34)
        ]);

        var dto = GeoJsonGeometryMapper.ToGeoJson(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Type, Is.EqualTo("Polygon"));
            Assert.That(dto.Coordinates, Has.Count.EqualTo(1));
            Assert.That(dto.Coordinates[0], Has.Count.EqualTo(5));
            Assert.That(dto.Coordinates[0][0][0], Is.EqualTo(106.12));
            Assert.That(dto.Coordinates[0][0][1], Is.EqualTo(10.34));
            Assert.That(dto.Coordinates[0][1][0], Is.EqualTo(106.56));
            Assert.That(dto.Coordinates[0][1][1], Is.EqualTo(10.34));
            Assert.That(dto.Coordinates[0][2][0], Is.EqualTo(106.56));
            Assert.That(dto.Coordinates[0][2][1], Is.EqualTo(10.78));
            Assert.That(dto.Coordinates[0][3][0], Is.EqualTo(106.12));
            Assert.That(dto.Coordinates[0][3][1], Is.EqualTo(10.78));
            Assert.That(dto.Coordinates[0][4][0], Is.EqualTo(106.12));
            Assert.That(dto.Coordinates[0][4][1], Is.EqualTo(10.34));
        });
    }

    [Test]
    public void ToGeoJson_PolygonWithHole_ReturnsHoleAsSecondRing()
    {
        var shell = _geometryFactory.CreateLinearRing([
            new Coordinate(106.10, 10.10),
            new Coordinate(106.90, 10.10),
            new Coordinate(106.90, 10.90),
            new Coordinate(106.10, 10.90),
            new Coordinate(106.10, 10.10)
        ]);
        var hole = _geometryFactory.CreateLinearRing([
            new Coordinate(106.30, 10.30),
            new Coordinate(106.70, 10.30),
            new Coordinate(106.70, 10.70),
            new Coordinate(106.30, 10.70),
            new Coordinate(106.30, 10.30)
        ]);
        var polygon = _geometryFactory.CreatePolygon(shell, [hole]);

        var dto = GeoJsonGeometryMapper.ToGeoJson(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Type, Is.EqualTo("Polygon"));
            Assert.That(dto.Coordinates, Has.Count.EqualTo(2));
            Assert.That(dto.Coordinates[1], Has.Count.EqualTo(5));
            Assert.That(dto.Coordinates[1][0][0], Is.EqualTo(106.30));
            Assert.That(dto.Coordinates[1][0][1], Is.EqualTo(10.30));
            Assert.That(dto.Coordinates[1][1][0], Is.EqualTo(106.70));
            Assert.That(dto.Coordinates[1][1][1], Is.EqualTo(10.30));
            Assert.That(dto.Coordinates[1][2][0], Is.EqualTo(106.70));
            Assert.That(dto.Coordinates[1][2][1], Is.EqualTo(10.70));
            Assert.That(dto.Coordinates[1][3][0], Is.EqualTo(106.30));
            Assert.That(dto.Coordinates[1][3][1], Is.EqualTo(10.70));
            Assert.That(dto.Coordinates[1][4][0], Is.EqualTo(106.30));
            Assert.That(dto.Coordinates[1][4][1], Is.EqualTo(10.30));
        });
    }

    [Test]
    public void ToGeoJson_Polygon_KeepsClosingCoordinate()
    {
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.12, 10.34),
            new Coordinate(106.56, 10.34),
            new Coordinate(106.56, 10.78),
            new Coordinate(106.12, 10.34)
        ]);

        var dto = GeoJsonGeometryMapper.ToGeoJson(polygon);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Coordinates[0], Has.Count.EqualTo(polygon.ExteriorRing.Coordinates.Length));
            Assert.That(dto.Coordinates[0][^1], Is.EqualTo(dto.Coordinates[0][0]));
        });
    }

    [Test]
    public void ToGeoJson_LineString_ReturnsAllVertices()
    {
        var line = _geometryFactory.CreateLineString([
            new Coordinate(106.12, 10.34),
            new Coordinate(106.34, 10.56),
            new Coordinate(106.56, 10.78)
        ]);

        var dto = GeoJsonGeometryMapper.ToGeoJson(line);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Type, Is.EqualTo("LineString"));
            Assert.That(dto.Coordinates, Has.Count.EqualTo(3));
            Assert.That(dto.Coordinates[0][0], Is.EqualTo(106.12));
            Assert.That(dto.Coordinates[0][1], Is.EqualTo(10.34));
            Assert.That(dto.Coordinates[1][0], Is.EqualTo(106.34));
            Assert.That(dto.Coordinates[1][1], Is.EqualTo(10.56));
            Assert.That(dto.Coordinates[2][0], Is.EqualTo(106.56));
            Assert.That(dto.Coordinates[2][1], Is.EqualTo(10.78));
        });
    }

    [Test]
    public void ToGeoJson_Point_ReturnsLongitudeLatitude()
    {
        var point = _geometryFactory.CreatePoint(new Coordinate(106.12, 10.34));

        var dto = GeoJsonGeometryMapper.ToGeoJson(point);

        Assert.Multiple(() =>
        {
            Assert.That(dto.Type, Is.EqualTo("Point"));
            Assert.That(dto.Coordinates, Has.Count.EqualTo(2));
            Assert.That(dto.Coordinates[0], Is.EqualTo(106.12));
            Assert.That(dto.Coordinates[1], Is.EqualTo(10.34));
        });
    }

    [Test]
    public void ToGeoJson_EachGeometry_ReturnsGeoJsonTypeName()
    {
        var polygon = _geometryFactory.CreatePolygon([
            new Coordinate(106.12, 10.34),
            new Coordinate(106.56, 10.34),
            new Coordinate(106.56, 10.78),
            new Coordinate(106.12, 10.34)
        ]);
        var line = _geometryFactory.CreateLineString([
            new Coordinate(106.12, 10.34),
            new Coordinate(106.56, 10.78)
        ]);
        var point = _geometryFactory.CreatePoint(new Coordinate(106.12, 10.34));

        var polygonDto = GeoJsonGeometryMapper.ToGeoJson(polygon);
        var lineDto = GeoJsonGeometryMapper.ToGeoJson(line);
        var pointDto = GeoJsonGeometryMapper.ToGeoJson(point);

        Assert.Multiple(() =>
        {
            Assert.That(polygonDto.Type, Is.EqualTo("Polygon"));
            Assert.That(lineDto.Type, Is.EqualTo("LineString"));
            Assert.That(pointDto.Type, Is.EqualTo("Point"));
        });
    }
}
