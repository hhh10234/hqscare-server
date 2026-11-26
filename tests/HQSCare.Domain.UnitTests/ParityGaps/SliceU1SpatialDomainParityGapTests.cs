using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU1SpatialDomainParityGapTests
{
    private static readonly GeometryFactory GeometryFactory4326 = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory GeometryFactory3857 = new(new PrecisionModel(), 3857);

    private static Polygon CreateRectPolygon(
        GeometryFactory factory,
        double minLon,
        double minLat,
        double maxLon,
        double maxLat) =>
        factory.CreatePolygon([
            new Coordinate(minLon, minLat),
            new Coordinate(maxLon, minLat),
            new Coordinate(maxLon, maxLat),
            new Coordinate(minLon, maxLat),
            new Coordinate(minLon, minLat)
        ]);

    private static Polygon CreateBowtiePolygon(GeometryFactory factory) =>
        factory.CreatePolygon([
            new Coordinate(0.0, 0.0),
            new Coordinate(1.0, 1.0),
            new Coordinate(0.0, 1.0),
            new Coordinate(1.0, 0.0),
            new Coordinate(0.0, 0.0)
        ]);

    private static LineString CreateLine(GeometryFactory factory, params Coordinate[] coordinates) =>
        factory.CreateLineString(coordinates);

    [Test]
    public void UT_OBZ_002_MemberOrchard_UpdateBoundary_WithNull_OnActiveOrchard_ShouldClearBoundaryToNull()
    {
        var orchard = MemberOrchard.Create("VO-01", "Orchard Alpha", "Ben Tre");
        var initialBoundary = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.80, 10.10);
        var setupResult = orchard.UpdateBoundary(initialBoundary);

        Assert.That(setupResult.IsSuccess, Is.True);
        Assert.That(orchard.Boundary, Is.Not.Null);

        var clearResult = orchard.UpdateBoundary(null);

        Assert.Multiple(() =>
        {
            Assert.That(clearResult.IsSuccess, Is.True);
            Assert.That(clearResult.Error, Is.EqualTo(Error.None));
            Assert.That(orchard.Boundary, Is.Null);
        });
    }

    [Test]
    public void UT_OBZ_003_MemberOrchard_UpdateBoundary_WhenInactive_ShouldFailAndPreservePriorBoundary()
    {
        var orchardWithBoundary = MemberOrchard.Create("VO-02", "Orchard Beta", "Ben Tre");
        var priorBoundary = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.80, 10.10);
        Assert.That(orchardWithBoundary.UpdateBoundary(priorBoundary).IsSuccess, Is.True);
        Assert.That(orchardWithBoundary.Deactivate("Seasonal audit").IsSuccess, Is.True);

        var candidateBoundary = CreateRectPolygon(GeometryFactory4326, 105.71, 10.01, 105.79, 10.09);
        var resultWithPrior = orchardWithBoundary.UpdateBoundary(candidateBoundary);

        var orchardWithNullBoundary = MemberOrchard.Create("VO-03", "Orchard Gamma", "Ben Tre");
        Assert.That(orchardWithNullBoundary.Deactivate("Seasonal audit").IsSuccess, Is.True);
        var resultWithNull = orchardWithNullBoundary.UpdateBoundary(candidateBoundary);

        Assert.Multiple(() =>
        {
            Assert.That(orchardWithBoundary.Status, Is.EqualTo(OrchardStatus.Inactive));
            Assert.That(resultWithPrior.IsFailure, Is.True);
            Assert.That(resultWithPrior.Error, Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard));
            Assert.That(resultWithPrior.Error.Code, Is.EqualTo("MemberOrchard.BoundaryRequiresActiveOrchard"));
            Assert.That(resultWithPrior.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(orchardWithBoundary.Boundary, Is.SameAs(priorBoundary));

            Assert.That(resultWithNull.IsFailure, Is.True);
            Assert.That(resultWithNull.Error, Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard));
            Assert.That(orchardWithNullBoundary.Boundary, Is.Null);
        });
    }

    [Test]
    public void UT_OBZ_005_MemberOrchard_UpdateBoundary_WithBowtieOrEmptyPolygon_ShouldFailAndKeepBoundary()
    {
        var orchard = MemberOrchard.Create("VO-04", "Orchard Delta", "Ben Tre");
        var initialBoundary = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.80, 10.10);
        Assert.That(orchard.UpdateBoundary(initialBoundary).IsSuccess, Is.True);

        var bowtiePolygon = CreateBowtiePolygon(GeometryFactory4326);
        var emptyPolygon = GeometryFactory4326.CreatePolygon();

        var bowtieResult = orchard.UpdateBoundary(bowtiePolygon);
        var emptyResult = orchard.UpdateBoundary(emptyPolygon);

        Assert.Multiple(() =>
        {
            Assert.That(bowtiePolygon.IsValid, Is.False);
            Assert.That(emptyPolygon.IsEmpty, Is.True);

            Assert.That(bowtieResult.IsFailure, Is.True);
            Assert.That(bowtieResult.Error, Is.EqualTo(MemberOrchardErrors.InvalidBoundaryGeometry));
            Assert.That(bowtieResult.Error.Code, Is.EqualTo("MemberOrchard.InvalidBoundaryGeometry"));
            Assert.That(bowtieResult.Error.Type, Is.EqualTo(ErrorType.Validation));

            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(MemberOrchardErrors.InvalidBoundaryGeometry));
            Assert.That(emptyResult.Error.Code, Is.EqualTo("MemberOrchard.InvalidBoundaryGeometry"));

            Assert.That(orchard.Boundary, Is.SameAs(initialBoundary));
        });
    }

    [Test]
    public void UT_OBZ_006_MemberOrchard_ValidateCoversAllZones_WithStrictlyInsideAndEdgeTouchingZones_ShouldSucceed()
    {
        var candidateBoundary = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.80, 10.10);
        var strictlyInsideZonePoly = CreateRectPolygon(GeometryFactory4326, 105.72, 10.02, 105.75, 10.05);
        var edgeTouchingZonePoly = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.72, 10.02);

        var result = MemberOrchard.ValidateCoversAllZones(
            candidateBoundary,
            [strictlyInsideZonePoly, edgeTouchingZonePoly]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Error, Is.EqualTo(Error.None));
        });
    }

    [Test]
    public void UT_OBZ_009_Zone_Create_WithInvalidInputs_ShouldThrowExpectedArgumentException()
    {
        var orchardId = Guid.NewGuid();
        var validPoly = CreateRectPolygon(GeometryFactory4326, 105.72, 10.02, 105.75, 10.05);
        var srid3857Poly = CreateRectPolygon(GeometryFactory3857, 105.72, 10.02, 105.75, 10.05);
        var bowtiePoly = CreateBowtiePolygon(GeometryFactory4326);
        var emptyPoly = GeometryFactory4326.CreatePolygon();
        var tooLongCode = new string('Z', Zone.MaxZoneCodeLength + 1);
        var tooLongName = new string('N', Zone.MaxZoneNameLength + 1);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => Zone.Create(Guid.Empty, "ZN-01", "Zone A", validPoly));
            Assert.Throws<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", "Zone A", srid3857Poly));
            Assert.Throws<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", "Zone A", bowtiePoly));
            Assert.Throws<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", "Zone A", emptyPoly));
            Assert.Throws<ArgumentNullException>(() => Zone.Create(orchardId, "ZN-01", "Zone A", null!));

            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, null!, "Zone A", validPoly));
            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, string.Empty, "Zone A", validPoly));
            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, "   ", "Zone A", validPoly));
            Assert.Throws<ArgumentException>(() => Zone.Create(orchardId, tooLongCode, "Zone A", validPoly));

            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", null!, validPoly));
            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", string.Empty, validPoly));
            Assert.Catch<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", "   ", validPoly));
            Assert.Throws<ArgumentException>(() => Zone.Create(orchardId, "ZN-01", tooLongName, validPoly));
        });
    }

    [Test]
    public void UT_OBZ_010_Zone_UpdateDetailsAndUpdatePolygon_WhenCoveringPlantingRows_ShouldTrimNameAndUpdatePolygon()
    {
        var initialPoly = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.76, 10.06);
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Initial Block", initialPoly);

        var seededRowLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.725, 10.02),
            new Coordinate(105.735, 10.02));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", seededRowLine);
        zone.AddPlantingRow(row);

        zone.UpdateDetails("  Updated Block  ");

        var targetPoly = CreateRectPolygon(GeometryFactory4326, 105.72, 10.015, 105.74, 10.03);
        var updateResult = zone.UpdatePolygon(targetPoly);

        Assert.Multiple(() =>
        {
            Assert.That(zone.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(zone.ZoneName, Is.EqualTo("Updated Block"));
            Assert.That(updateResult.IsSuccess, Is.True);
            Assert.That(updateResult.Error, Is.EqualTo(Error.None));
            Assert.That(zone.ZonePolygon, Is.SameAs(targetPoly));
        });
    }

    [Test]
    public void UT_OBZ_011_Zone_UpdatePolygon_WithInvalidSridGeometryOrExcludedRow_ShouldFailAndPreservePolygon()
    {
        var originalPoly = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.76, 10.06);
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Block Alpha", originalPoly);

        var rowLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.73, 10.02),
            new Coordinate(105.73, 10.03));
        zone.AddPlantingRow(PlantingRow.Create(zone.Id, "ROW-01", "Row 1", rowLine));

        var srid3857Poly = CreateRectPolygon(GeometryFactory3857, 105.70, 10.00, 105.76, 10.06);
        var bowtiePoly = CreateBowtiePolygon(GeometryFactory4326);
        var emptyPoly = GeometryFactory4326.CreatePolygon();
        var shrunkPoly = CreateRectPolygon(GeometryFactory4326, 105.71, 10.01, 105.72, 10.04);

        var sridResult = zone.UpdatePolygon(srid3857Poly);
        var bowtieResult = zone.UpdatePolygon(bowtiePoly);
        var emptyResult = zone.UpdatePolygon(emptyPoly);
        var shrunkResult = zone.UpdatePolygon(shrunkPoly);

        Assert.Multiple(() =>
        {
            Assert.That(sridResult.IsFailure, Is.True);
            Assert.That(sridResult.Error, Is.EqualTo(ZoneErrors.InvalidSrid));
            Assert.That(sridResult.Error.Code, Is.EqualTo("Zone.InvalidSrid"));

            Assert.That(bowtieResult.IsFailure, Is.True);
            Assert.That(bowtieResult.Error, Is.EqualTo(ZoneErrors.InvalidGeometry));
            Assert.That(bowtieResult.Error.Code, Is.EqualTo("Zone.InvalidGeometry"));

            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(ZoneErrors.InvalidGeometry));

            Assert.That(shrunkResult.IsFailure, Is.True);
            Assert.That(shrunkResult.Error, Is.EqualTo(ZoneErrors.DoesNotContainAllPlantingRows));
            Assert.That(shrunkResult.Error.Code, Is.EqualTo("Zone.DoesNotContainAllPlantingRows"));

            Assert.Throws<ArgumentNullException>(() => zone.UpdatePolygon(null!));
            Assert.That(zone.ZonePolygon, Is.SameAs(originalPoly));
        });
    }

    [Test]
    public void UT_OBZ_012_Zone_ValidateWithinOrchard_WithInsideAndEdgeTouchingPolygons_ShouldSucceed()
    {
        var orchardBoundary = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.80, 10.10);
        var strictlyInsideZone = CreateRectPolygon(GeometryFactory4326, 105.72, 10.02, 105.76, 10.06);
        var edgeTouchingZone = CreateRectPolygon(GeometryFactory4326, 105.70, 10.00, 105.73, 10.03);

        var insideResult = Zone.ValidateWithinOrchard(strictlyInsideZone, orchardBoundary);
        var edgeTouchingResult = Zone.ValidateWithinOrchard(edgeTouchingZone, orchardBoundary);

        Assert.Multiple(() =>
        {
            Assert.That(insideResult.IsSuccess, Is.True);
            Assert.That(insideResult.Error, Is.EqualTo(Error.None));
            Assert.That(edgeTouchingResult.IsSuccess, Is.True);
            Assert.That(edgeTouchingResult.Error, Is.EqualTo(Error.None));
        });
    }

    [Test]
    public void UT_OBZ_014_Zone_ValidateNoOverlap_ShouldAllowSharedEdgeAndRejectInteriorOverlapIdenticalAndNested()
    {
        var existingAlpha = CreateRectPolygon(GeometryFactory4326, 105.71, 10.01, 105.73, 10.03);
        var edgeTouching = CreateRectPolygon(GeometryFactory4326, 105.73, 10.01, 105.75, 10.03);
        var interiorOverlap = CreateRectPolygon(GeometryFactory4326, 105.72, 10.02, 105.74, 10.04);
        var identicalPoly = CreateRectPolygon(GeometryFactory4326, 105.71, 10.01, 105.73, 10.03);
        var nestedSubPoly = CreateRectPolygon(GeometryFactory4326, 105.715, 10.015, 105.725, 10.025);

        var edgeTouchingResult = Zone.ValidateNoOverlap(edgeTouching, [existingAlpha]);
        var overlapResult = Zone.ValidateNoOverlap(interiorOverlap, [existingAlpha]);
        var identicalResult = Zone.ValidateNoOverlap(identicalPoly, [existingAlpha]);
        var nestedResult = Zone.ValidateNoOverlap(nestedSubPoly, [existingAlpha]);

        Assert.Multiple(() =>
        {
            Assert.That(existingAlpha.Intersection(edgeTouching).Area, Is.EqualTo(0.0));
            Assert.That(edgeTouchingResult.IsSuccess, Is.True);
            Assert.That(edgeTouchingResult.Error, Is.EqualTo(Error.None));

            Assert.That(overlapResult.IsFailure, Is.True);
            Assert.That(overlapResult.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));
            Assert.That(overlapResult.Error.Code, Is.EqualTo("Zone.OverlapsWithExistingZone"));
            Assert.That(overlapResult.Error.Type, Is.EqualTo(ErrorType.Conflict));

            Assert.That(identicalResult.IsFailure, Is.True);
            Assert.That(identicalResult.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));

            Assert.That(nestedResult.IsFailure, Is.True);
            Assert.That(nestedResult.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));
        });
    }

    [Test]
    public void UT_PLR_002_PlantingRow_Create_WithWhitespacePaddedExactMaxLengths_ShouldSucceedAndNormalize()
    {
        var zoneId = Guid.NewGuid();
        var line = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04));
        var paddedCode = $"  {new string('r', PlantingRow.MaxRowCodeLength)}  ";
        var paddedName = $"  {new string('N', PlantingRow.MaxRowNameLength)}  ";

        var row = PlantingRow.Create(zoneId, paddedCode, paddedName, line);

        Assert.Multiple(() =>
        {
            Assert.That(row.ZoneId, Is.EqualTo(zoneId));
            Assert.That(row.RowCode, Has.Length.EqualTo(PlantingRow.MaxRowCodeLength));
            Assert.That(row.RowCode, Is.EqualTo(new string('R', PlantingRow.MaxRowCodeLength)));
            Assert.That(row.RowName, Has.Length.EqualTo(PlantingRow.MaxRowNameLength));
            Assert.That(row.RowName, Is.EqualTo(new string('N', PlantingRow.MaxRowNameLength)));
            Assert.That(row.RowLineGeometry, Is.SameAs(line));
        });
    }

    [Test]
    public void UT_PLR_004_PlantingRow_UpdateDetailsAndUpdateGeometry_ShouldKeepRowCodeImmutable()
    {
        var initialLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04));
        var updatedLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.74, 10.04));

        var row = PlantingRow.Create(Guid.NewGuid(), "ROW-01", "Initial Row", initialLine);
        row.UpdateDetails("  Updated Row Name  ");
        var geoResult = row.UpdateGeometry(updatedLine);

        Assert.Multiple(() =>
        {
            Assert.That(row.RowName, Is.EqualTo("Updated Row Name"));
            Assert.That(row.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(geoResult.IsSuccess, Is.True);
            Assert.That(geoResult.Error, Is.EqualTo(Error.None));
            Assert.That(row.RowLineGeometry, Is.SameAs(updatedLine));
        });
    }

    [Test]
    public void UT_PLR_005_PlantingRow_UpdateDetailsAndUpdateGeometry_WithAbnormalInputs_ShouldFailWithoutMutatingGeometry()
    {
        var originalLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04));
        var row = PlantingRow.Create(Guid.NewGuid(), "ROW-01", "Stable Row", originalLine);

        var line3857 = CreateLine(
            GeometryFactory3857,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04));
        var emptyLine = GeometryFactory4326.CreateLineString([]);
        var degenerateLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.72, 10.02));
        var nanLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(double.NaN, 10.02),
            new Coordinate(105.74, 10.04));
        var singlePointLine = new SinglePointLineString();

        var sridResult = row.UpdateGeometry(line3857);
        var emptyResult = row.UpdateGeometry(emptyLine);
        var degenerateResult = row.UpdateGeometry(degenerateLine);
        var nanResult = row.UpdateGeometry(nanLine);
        var insufficientResult = row.UpdateGeometry(singlePointLine);

        var figureEightLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04),
            new Coordinate(105.74, 10.02),
            new Coordinate(105.72, 10.04),
            new Coordinate(105.72, 10.02));

        Assert.Multiple(() =>
        {
            Assert.Catch<ArgumentException>(() => row.UpdateDetails(null!));
            Assert.Catch<ArgumentException>(() => row.UpdateDetails(string.Empty));
            Assert.Catch<ArgumentException>(() => row.UpdateDetails("   "));
            Assert.Throws<ArgumentException>(() => row.UpdateDetails(new string('X', PlantingRow.MaxRowNameLength + 1)));
            Assert.That(row.RowName, Is.EqualTo("Stable Row"));

            Assert.Throws<ArgumentNullException>(() => row.UpdateGeometry(null!));

            Assert.That(sridResult.IsFailure, Is.True);
            Assert.That(sridResult.Error, Is.EqualTo(PlantingRowErrors.InvalidSrid));

            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));

            Assert.That(degenerateResult.IsFailure, Is.True);
            Assert.That(degenerateResult.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));

            Assert.That(nanResult.IsFailure, Is.True);
            Assert.That(nanResult.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));

            Assert.That(insufficientResult.IsFailure, Is.True);
            Assert.That(insufficientResult.Error, Is.EqualTo(PlantingRowErrors.InsufficientPoints));
            Assert.That(insufficientResult.Error.Code, Is.EqualTo("PlantingRow.InsufficientPoints"));

            Assert.That(row.RowLineGeometry, Is.SameAs(originalLine));

            Assert.That(figureEightLine.IsValid, Is.True);
            Assert.That(figureEightLine.IsSimple, Is.False);
        });
    }

    [Test]
    public void UT_PLR_006_PlantingRow_ValidateWithinZone_ShouldAllowEdgeTouchingAndRejectHoleCrossingOrOutside()
    {
        var outerRing = GeometryFactory4326.CreateLinearRing([
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);
        var interiorHole = GeometryFactory4326.CreateLinearRing([
            new Coordinate(105.74, 10.04),
            new Coordinate(105.74, 10.06),
            new Coordinate(105.76, 10.06),
            new Coordinate(105.76, 10.04),
            new Coordinate(105.74, 10.04)
        ]);
        var zoneWithHole = GeometryFactory4326.CreatePolygon(outerRing, [interiorHole]);

        var strictlyInsideLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.71, 10.01),
            new Coordinate(105.73, 10.03));
        var edgeTouchingLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.70, 10.01),
            new Coordinate(105.70, 10.09));
        var holeCrossingLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.73, 10.05),
            new Coordinate(105.77, 10.05));
        var outsideLine = CreateLine(
            GeometryFactory4326,
            new Coordinate(105.78, 10.05),
            new Coordinate(105.82, 10.05));

        var insideResult = PlantingRow.ValidateWithinZone(strictlyInsideLine, zoneWithHole);
        var edgeResult = PlantingRow.ValidateWithinZone(edgeTouchingLine, zoneWithHole);
        var holeResult = PlantingRow.ValidateWithinZone(holeCrossingLine, zoneWithHole);
        var outsideResult = PlantingRow.ValidateWithinZone(outsideLine, zoneWithHole);

        Assert.Multiple(() =>
        {
            Assert.That(zoneWithHole.IsValid, Is.True);
            Assert.That(insideResult.IsSuccess, Is.True);
            Assert.That(edgeResult.IsSuccess, Is.True);

            Assert.That(holeResult.IsFailure, Is.True);
            Assert.That(holeResult.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
            Assert.That(holeResult.Error.Code, Is.EqualTo("PlantingRow.NotWithinZonePolygon"));

            Assert.That(outsideResult.IsFailure, Is.True);
            Assert.That(outsideResult.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
        });
    }

    private sealed class SinglePointLineString : LineString
    {
        public SinglePointLineString()
            : base(
                GeometryFactory4326.CoordinateSequenceFactory.Create([
                    new Coordinate(105.72, 10.02),
                    new Coordinate(105.74, 10.04)
                ]),
                GeometryFactory4326)
        {
        }

        // Force IsValid to true so PlantingRow.UpdateGeometry reaches the defensive NumPoints < 2 guard.
        public override bool IsValid => true;

        public override int NumPoints => 1;
    }
}
