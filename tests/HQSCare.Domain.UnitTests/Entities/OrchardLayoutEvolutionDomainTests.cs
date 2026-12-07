using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class OrchardLayoutEvolutionDomainTests
{
    private static readonly GeometryFactory Wgs84Factory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory Srid3857Factory = new(new PrecisionModel(), 3857);

    private static Polygon CreateWgs84Box(double minLon, double minLat, double maxLon, double maxLat) =>
        Wgs84Factory.CreatePolygon([
            new Coordinate(minLon, minLat),
            new Coordinate(maxLon, minLat),
            new Coordinate(maxLon, maxLat),
            new Coordinate(minLon, maxLat),
            new Coordinate(minLon, minLat)
        ]);

    [Test]
    public void PlantPosition_SoftDelete_SetsFlagsAndIsIdempotent()
    {
        var rowId = Guid.NewGuid();
        var position = PlantPosition.Create(rowId, 1, Wgs84Factory.CreatePoint(new Coordinate(106.7001, 10.7701)));
        var firstDeletedAt = new DateTimeOffset(2026, 12, 5, 1, 0, 0, TimeSpan.Zero);
        var secondDeletedAt = firstDeletedAt.AddHours(2);

        position.SoftDelete(firstDeletedAt);
        position.SoftDelete(secondDeletedAt);

        Assert.Multiple(() =>
        {
            Assert.That(position.IsDeleted, Is.True);
            Assert.That(position.DeletedAt, Is.EqualTo(firstDeletedAt));
        });
    }

    [Test]
    public void PlantingRow_SoftDelete_ArchivesRowNameWithoutExceedingMaxLengthAndIsIdempotent()
    {
        var zoneId = Guid.NewGuid();
        var line = Wgs84Factory.CreateLineString([
            new Coordinate(106.7001, 10.7701),
            new Coordinate(106.7009, 10.7701)
        ]);
        var longName = new string('A', PlantingRow.MaxRowNameLength);
        var row = PlantingRow.Create(zoneId, longName, line);
        var firstDeletedAt = new DateTimeOffset(2026, 12, 5, 2, 0, 0, TimeSpan.Zero);

        row.SoftDelete(firstDeletedAt);
        var archivedNameAfterFirstCall = row.RowName;

        row.SoftDelete(firstDeletedAt.AddMinutes(30));

        Assert.Multiple(() =>
        {
            Assert.That(row.IsDeleted, Is.True);
            Assert.That(row.DeletedAt, Is.EqualTo(firstDeletedAt));
            Assert.That(row.RowName, Is.EqualTo(archivedNameAfterFirstCall));
            Assert.That(row.RowName.Length, Is.LessThanOrEqualTo(PlantingRow.MaxRowNameLength));
            Assert.That(row.RowName, Does.EndWith($"~del~{row.Id:N}"));
        });
    }

    [Test]
    public void PlantingRow_BuildArchivedRowName_TruncatingAtHighSurrogateDropsDanglingHighSurrogate()
    {
        var rowId = Guid.NewGuid();
        var nameWithBoundarySurrogate = new string('A', 62) + "\U0001F333" + "tail";

        var archived = PlantingRow.BuildArchivedRowName(nameWithBoundarySurrogate, rowId);

        Assert.Multiple(() =>
        {
            Assert.That(archived.Length, Is.LessThanOrEqualTo(PlantingRow.MaxRowNameLength));
            Assert.That(archived, Does.StartWith(new string('A', 62) + "~del~"));
            Assert.That(archived, Does.EndWith($"~del~{rowId:N}"));
            Assert.That(archived.Any(char.IsSurrogate), Is.False);
        });
    }

    [Test]
    public void Zone_RelocatePolygon_UpdatesPolygonAndValidatesSridAndGeometry()
    {
        var orchardId = Guid.NewGuid();
        var originalPolygon = CreateWgs84Box(106.7000, 10.7700, 106.7010, 10.7710);
        var zone = Zone.Create(orchardId, "Zone Alpha", originalPolygon);
        var row = PlantingRow.Create(zone.Id, "Row 1", Wgs84Factory.CreateLineString([
            new Coordinate(106.7002, 10.7705),
            new Coordinate(106.7008, 10.7705)
        ]));
        zone.AddPlantingRow(row);

        var wrongSridPolygon = Srid3857Factory.CreatePolygon([
            new Coordinate(0, 0),
            new Coordinate(10, 0),
            new Coordinate(10, 10),
            new Coordinate(0, 10),
            new Coordinate(0, 0)
        ]);
        var wrongSridResult = zone.RelocatePolygon(wrongSridPolygon);

        var emptyPolygon = Wgs84Factory.CreatePolygon();
        var emptyResult = zone.RelocatePolygon(emptyPolygon);

        var relocatedPolygon = CreateWgs84Box(108.4500, 11.9400, 108.4510, 11.9410);
        var successResult = zone.RelocatePolygon(relocatedPolygon);

        Assert.Multiple(() =>
        {
            Assert.That(wrongSridResult.IsFailure, Is.True);
            Assert.That(wrongSridResult.Error, Is.EqualTo(ZoneErrors.InvalidSrid));
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(ZoneErrors.InvalidGeometry));
            Assert.That(successResult.IsSuccess, Is.True);
            Assert.That(zone.ZonePolygon, Is.EqualTo(relocatedPolygon));
        });
    }

    [Test]
    public void OrchardLayoutVersion_CreateCanDeleteAndUpdateMetadata_EnforcesSystemRulesAndLimits()
    {
        var orchardId = Guid.NewGuid();
        var cropSeasonId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var capturedAt = new DateTimeOffset(2026, 12, 5, 3, 0, 0, TimeSpan.Zero);

        var manual = OrchardLayoutVersion.Create(
            orchardId,
            1,
            "  Baseline Layout  ",
            "  Captured manually  ",
            OrchardLayoutVersion.SourceTypeManual,
            cropSeasonId,
            "  Spring 2026  ",
            capturedAt,
            userId,
            zoneCount: 3,
            rowCount: 15,
            positionCount: 150,
            activePlantCount: 120,
            boundaryAreaSquareMeters: 4200.25,
            compressedPayload: [1, 2, 3]);

        var preRelocate = OrchardLayoutVersion.Create(
            orchardId,
            2,
            "Auto-captured before relocate",
            null,
            OrchardLayoutVersion.SourceTypeAutoBeforeRelocate,
            null,
            null,
            capturedAt,
            userId,
            3,
            15,
            150,
            120,
            4200.25,
            [1, 2, 3]);

        var seasonClosed = OrchardLayoutVersion.Create(
            orchardId,
            3,
            "Season closed",
            null,
            OrchardLayoutVersion.SourceTypeCropSeasonClosed,
            cropSeasonId,
            "Spring 2026",
            capturedAt,
            userId,
            3,
            15,
            150,
            120,
            4200.25,
            [1, 2, 3]);

        manual.UpdateMetadata("  Updated Layout Name  ", "   ");

        Assert.Multiple(() =>
        {
            Assert.That(manual.IsSystemVersion, Is.False);
            Assert.That(manual.CanDelete().IsSuccess, Is.True);
            Assert.That(manual.VersionName, Is.EqualTo("Updated Layout Name"));
            Assert.That(manual.Notes, Is.Null);
            Assert.That(manual.CropSeasonName, Is.EqualTo("Spring 2026"));

            Assert.That(preRelocate.IsSystemVersion, Is.True);
            Assert.That(preRelocate.CanDelete().Error, Is.EqualTo(OrchardLayoutVersionErrors.CannotDeleteSystemVersion));

            Assert.That(seasonClosed.IsSystemVersion, Is.True);
            Assert.That(seasonClosed.CanDelete().Error, Is.EqualTo(OrchardLayoutVersionErrors.CannotDeleteSystemVersion));

            Assert.Throws<ArgumentException>(() => OrchardLayoutVersion.Create(
                orchardId,
                4,
                "Invalid",
                null,
                "InvalidSource",
                null,
                null,
                capturedAt,
                userId,
                1,
                1,
                1,
                0,
                100,
                [1]));

            Assert.Throws<ArgumentException>(() => OrchardLayoutVersion.Create(
                orchardId,
                5,
                "EmptyPayload",
                null,
                OrchardLayoutVersion.SourceTypeManual,
                null,
                null,
                capturedAt,
                userId,
                1,
                1,
                1,
                0,
                100,
                []));
        });
    }
}
