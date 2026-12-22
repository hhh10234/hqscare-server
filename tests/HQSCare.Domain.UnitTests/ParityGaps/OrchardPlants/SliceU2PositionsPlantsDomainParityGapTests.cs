using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

[TestFixture]
public sealed partial class SliceU2PositionsPlantsDomainParityGapTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly _today = new(2026, 11, 6);

    private static Polygon CreateZoneWithHolePolygon()
    {
        var outerShell = _geometryFactory.CreateLinearRing(
        [
            new Coordinate(105.71, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.71, 10.10),
            new Coordinate(105.71, 10.00)
        ]);

        var interiorHole = _geometryFactory.CreateLinearRing(
        [
            new Coordinate(105.72, 10.02),
            new Coordinate(105.72, 10.04),
            new Coordinate(105.74, 10.04),
            new Coordinate(105.74, 10.02),
            new Coordinate(105.72, 10.02)
        ]);

        return _geometryFactory.CreatePolygon(outerShell, [interiorHole]);
    }

    private static Polygon CreateSimpleZonePolygon() =>
        _geometryFactory.CreatePolygon(
        [
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);
}
