using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;
using HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.CreateZone;
using HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.DeleteZone;
using HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;
using HQSCare.Application.Features.Orchards.Commands.UpdateZone;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardBoundary;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRowById;
using HQSCare.Application.Features.Orchards.Queries.GetPlantingRows;
using HQSCare.Application.Features.Orchards.Queries.GetZoneById;
using HQSCare.Application.Features.Orchards.Queries.GetZonesPaged;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU1SpatialApplicationParityGapTests
{
    private static readonly GeometryFactory GeometryFactory4326 = new(new PrecisionModel(), 4326);
    private static readonly byte[] ValidRowVersionBytes = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly string ValidRowVersionBase64 = Convert.ToBase64String(ValidRowVersionBytes);
    private static readonly string SevenByteRowVersionBase64 = Convert.ToBase64String(new byte[7]);
    private static readonly string NineByteRowVersionBase64 = Convert.ToBase64String(new byte[9]);
    private static readonly string[] ExpectedOrchardBoundaryRvDoubleRule =
        [MemberOrchardValidationCodes.RowVersionRequired, MemberOrchardValidationCodes.RowVersionInvalidFormat];
    private static readonly string[] ExpectedZoneRvDoubleRule =
        [ZoneValidationCodes.RowVersionRequired, ZoneValidationCodes.RowVersionInvalidFormat];
    private static readonly string[] ExpectedPlantingRowRvDoubleRule =
        [PlantingRowValidationCodes.RowVersionRequired, PlantingRowValidationCodes.RowVersionInvalidFormat];
    private static readonly string[] ExpectedPlantingRowRvRequiredOnly =
        [PlantingRowValidationCodes.RowVersionRequired];

    private static GeoJsonPolygonDto CreateBoundaryDto() =>
        new(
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

    private static GeoJsonPolygonDto CreateBoundaryWithHoleDto() =>
        new(
            "Polygon",
            [
                [
                    [105.70, 10.00],
                    [105.80, 10.00],
                    [105.80, 10.10],
                    [105.70, 10.10],
                    [105.70, 10.00]
                ],
                [
                    [105.71000001, 10.01000001],
                    [105.71000001, 10.05000001],
                    [105.75000001, 10.05000001],
                    [105.75000001, 10.01000001],
                    [105.71000001, 10.01000001]
                ]
            ]);

    private static GeoJsonPolygonDto CreateZoneDto() =>
        new(
            "Polygon",
            [
                [
                    [105.72, 10.02],
                    [105.75, 10.02],
                    [105.75, 10.05],
                    [105.72, 10.05],
                    [105.72, 10.02]
                ]
            ]);

    private static GeoJsonPolygonDto CreateBowtiePolygonDto() =>
        new(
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

    private static GeoJsonLineStringDto CreateLineDto() =>
        new(
            "LineString",
            [
                [105.725, 10.025],
                [105.745, 10.045]
            ]);

    private static Polygon CreateOrchardPolygon() =>
        GeometryFactory4326.CreatePolygon([
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);

    private static Polygon CreateZonePolygon(
        double minLon = 105.72,
        double minLat = 10.02,
        double maxLon = 105.75,
        double maxLat = 10.05) =>
        GeometryFactory4326.CreatePolygon([
            new Coordinate(minLon, minLat),
            new Coordinate(maxLon, minLat),
            new Coordinate(maxLon, maxLat),
            new Coordinate(minLon, maxLat),
            new Coordinate(minLon, minLat)
        ]);

    private static LineString CreateRowLine() =>
        GeometryFactory4326.CreateLineString([
            new Coordinate(105.725, 10.025),
            new Coordinate(105.745, 10.045)
        ]);

    [Test]
    public async Task UT_GOB_001_GetOrchardBoundaryQueryHandler_WithPopulatedPolygon_ShouldReturnDtoAndErrorNone()
    {
        var orchardId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            BoundaryResponse = new BoundaryDto(orchardId, CreateBoundaryDto(), "AAAAAA==")
        };
        var handler = new GetOrchardBoundaryQueryHandler(queries, new FakeCurrentUser(ownerId));

        var result = await handler.Handle(new GetOrchardBoundaryQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Error, Is.EqualTo(Error.None));
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.Boundary, Is.Not.Null);
            Assert.That(result.Value.Boundary!.Type, Is.EqualTo("Polygon"));
            Assert.That(result.Value.Boundary.Coordinates[0], Has.Length.EqualTo(5));
            Assert.That(result.Value.Boundary.Coordinates[0][0][0], Is.EqualTo(105.70));
            Assert.That(result.Value.Boundary.Coordinates[0][0][1], Is.EqualTo(10.00));
            Assert.That(result.Value.RowVersion, Is.EqualTo("AAAAAA=="));
        });
    }

    [Test]
    public async Task UT_GOB_002_GetOrchardBoundaryQueryHandler_WhenNotOwner_ShouldReturnNotFoundWithErrorTypeNotFound()
    {
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = false };
        var handler = new GetOrchardBoundaryQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetOrchardBoundaryQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("MemberOrchard.NotFound"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
        });
    }

    [Test]
    public async Task UT_GOB_003_GetOrchardBoundaryQueryHandler_WhenOwnerButResponseNull_ShouldReturnNotFound()
    {
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            BoundaryResponse = null
        };
        var handler = new GetOrchardBoundaryQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetOrchardBoundaryQuery(orchardId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("MemberOrchard.NotFound"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
        });
    }

    [Test]
    public void UT_GOB_004_GetOrchardBoundaryQueryValidator_WhenOrchardIdValid_ShouldPassValidation()
    {
        var validator = new GetOrchardBoundaryQueryValidator();

        var result = validator.TestValidate(new GetOrchardBoundaryQuery(Guid.NewGuid()));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void UT_GOB_005_GetOrchardBoundaryQueryValidator_WhenOrchardIdEmpty_ShouldFailWithOrchardIdRequired()
    {
        var validator = new GetOrchardBoundaryQueryValidator();

        var result = validator.TestValidate(new GetOrchardBoundaryQuery(Guid.Empty));

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired)
            .WithErrorMessage("Orchard identifier is required.");
    }

    [Test]
    public void UT_OBZ_017_GeoJsonPolygonParser_WithInteriorHoleAnd8DecimalPrecision_ShouldRoundTripViaFromPolygon()
    {
        var dto = CreateBoundaryWithHoleDto();

        var parsed = GeoJsonPolygonParser.TryParsePolygon(dto, out var polygon, out var error);
        var isValid = GeoJsonPolygonParser.IsValidGeoJson(dto);
        var mapped = GeoJsonPolygonParser.FromPolygon(polygon);

        Assert.That(polygon, Is.Not.Null);
        Assert.That(mapped, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.True);
            Assert.That(error, Is.Null);
            Assert.That(isValid, Is.True);
            Assert.That(polygon!.SRID, Is.EqualTo(4326));
            Assert.That(polygon.NumInteriorRings, Is.EqualTo(1));

            Assert.That(mapped!.Type, Is.EqualTo("Polygon"));
            Assert.That(mapped.Coordinates, Has.Length.EqualTo(2));
            Assert.That(mapped.Coordinates[0][0], Is.EqualTo(mapped.Coordinates[0][^1]));
            Assert.That(mapped.Coordinates[1][0], Is.EqualTo(mapped.Coordinates[1][^1]));
            Assert.That(mapped.Coordinates[1][0][0], Is.EqualTo(105.71000001));
            Assert.That(mapped.Coordinates[1][0][1], Is.EqualTo(10.01000001));
            Assert.That(mapped.Coordinates[1][2][0], Is.EqualTo(105.75000001));
            Assert.That(mapped.Coordinates[1][2][1], Is.EqualTo(10.05000001));

            Assert.That(GeoJsonPolygonParser.FromPolygon(null), Is.Null);
            Assert.That(GeoJsonPolygonParser.FromPolygon(GeometryFactory4326.CreatePolygon()), Is.Null);
        });
    }

    [Test]
    public void UT_OBZ_018_GeoJsonPolygonParser_WithAllMalformedGeometryVariants_ShouldReturnFalse()
    {
        GeoJsonPolygonDto[] invalidDtos =
        [
            new GeoJsonPolygonDto("polygon", CreateBoundaryDto().Coordinates),
            new GeoJsonPolygonDto("POLYGON", CreateBoundaryDto().Coordinates),
            new GeoJsonPolygonDto(string.Empty, CreateBoundaryDto().Coordinates),
            new GeoJsonPolygonDto("MultiPolygon", CreateBoundaryDto().Coordinates),
            new GeoJsonPolygonDto("Polygon", []),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80, 10.00], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80, 10.00], [105.70, 10.00], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80, 10.00], [105.80, 10.10], [105.70, 10.10]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70], [105.80, 10.00], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00, 0.0], [105.80, 10.00], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80, 10.00, 0.0], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [double.NaN, 10.00], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [double.PositiveInfinity, 10.00], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.80, double.NegativeInfinity], [105.80, 10.10], [105.70, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[185.0, 10.00], [105.80, 10.00], [105.80, 10.10], [185.0, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[-181.0, 10.00], [105.80, 10.00], [105.80, 10.10], [-181.0, 10.00]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, 91.0], [105.80, 10.00], [105.80, 10.10], [105.70, 91.0]]]),
            new GeoJsonPolygonDto("Polygon", [[[105.70, -91.0], [105.80, 10.00], [105.80, 10.10], [105.70, -91.0]]]),
            CreateBowtiePolygonDto()
        ];

        Assert.Multiple(() =>
        {
            Assert.That(GeoJsonPolygonParser.TryParsePolygon(null, out var nullPoly, out var nullErr), Is.False);
            Assert.That(nullPoly, Is.Null);
            Assert.That(nullErr, Is.Not.Null);
            Assert.That(GeoJsonPolygonParser.IsValidGeoJson(null), Is.False);

            foreach (var invalid in invalidDtos)
            {
                var parsed = GeoJsonPolygonParser.TryParsePolygon(invalid, out var poly, out var err);
                Assert.That(parsed, Is.False);
                Assert.That(poly, Is.Null);
                Assert.That(err, Is.Not.Null);
                Assert.That(GeoJsonPolygonParser.IsValidGeoJson(invalid), Is.False);
            }
        });
    }

    [Test]
    public void UT_OBZ_019_RowVersionHelper_DirectTryParseAndEmptyToBase64_ShouldHandleEdgeTokens()
    {
        var exactOk = RowVersionHelper.TryParse(ValidRowVersionBase64, out var exactBytes);
        var paddedOk = RowVersionHelper.TryParse($"  {ValidRowVersionBase64}  ", out var paddedBytes);
        var sevenByteOk = RowVersionHelper.TryParse(SevenByteRowVersionBase64, out var sevenBytes);
        var nineByteOk = RowVersionHelper.TryParse(NineByteRowVersionBase64, out var nineBytes);
        var nullOk = RowVersionHelper.TryParse(null, out var nullBytes);
        var emptyOk = RowVersionHelper.TryParse(string.Empty, out var emptyBytes);
        var spaceOk = RowVersionHelper.TryParse("   ", out var spaceBytes);
        var badOk = RowVersionHelper.TryParse("not-base64!", out var badBytes);

        Assert.Multiple(() =>
        {
            Assert.That(exactOk, Is.True);
            Assert.That(exactBytes, Is.EqualTo(ValidRowVersionBytes));

            Assert.That(paddedOk, Is.True);
            Assert.That(paddedBytes, Is.EqualTo(ValidRowVersionBytes));

            Assert.That(sevenByteOk, Is.False);
            Assert.That(sevenBytes, Is.Empty);
            Assert.That(nineByteOk, Is.False);
            Assert.That(nineBytes, Is.Empty);
            Assert.That(nullOk, Is.False);
            Assert.That(nullBytes, Is.Empty);
            Assert.That(emptyOk, Is.False);
            Assert.That(emptyBytes, Is.Empty);
            Assert.That(spaceOk, Is.False);
            Assert.That(spaceBytes, Is.Empty);
            Assert.That(badOk, Is.False);
            Assert.That(badBytes, Is.Empty);

            Assert.That(RowVersionHelper.ToBase64(null), Is.EqualTo(string.Empty));
            Assert.That(RowVersionHelper.ToBase64([]), Is.EqualTo(string.Empty));
        });
    }

    [Test]
    public void UT_OBZ_021_ConfigureOrchardBoundaryCommandValidator_WithEmptyOrchardWhitespaceRowVersionAnd7ByteToken_ShouldEmitExactCodes()
    {
        var validator = new ConfigureOrchardBoundaryCommandValidator();

        var emptyOrchardResult = validator.TestValidate(
            new ConfigureOrchardBoundaryCommand(Guid.Empty, CreateBoundaryDto(), ValidRowVersionBase64));
        var whitespaceRowVersionResult = validator.TestValidate(
            new ConfigureOrchardBoundaryCommand(Guid.NewGuid(), CreateBoundaryDto(), "   "));
        var sevenByteRowVersionResult = validator.TestValidate(
            new ConfigureOrchardBoundaryCommand(Guid.NewGuid(), CreateBoundaryDto(), SevenByteRowVersionBase64));

        var whitespaceCodes = whitespaceRowVersionResult.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(ConfigureOrchardBoundaryCommand.RowVersion), StringComparison.Ordinal))
            .Select(e => e.ErrorCode);

        Assert.Multiple(() =>
        {
            emptyOrchardResult.ShouldHaveValidationErrorFor(x => x.OrchardId)
                .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired);

            Assert.That(whitespaceCodes, Is.EquivalentTo(ExpectedOrchardBoundaryRvDoubleRule));

            sevenByteRowVersionResult.ShouldHaveValidationErrorFor(x => x.RowVersion)
                .WithErrorCode(MemberOrchardValidationCodes.RowVersionInvalidFormat);
        });
    }

    [Test]
    public async Task UT_OBZ_022_ConfigureOrchardBoundaryCommandHandler_WithHoleRingAndCorrectionAudit_ShouldPersistExactHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var priorBoundary = CreateOrchardPolygon();
        orchard.UpdateBoundary(priorBoundary);
        var expectedOldValues = JsonSerializer.Serialize(GeoJsonPolygonParser.FromPolygon(priorBoundary));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var handler = new ConfigureOrchardBoundaryCommandHandler(
            orchardRepo,
            zoneRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            TimeProvider.System);

        var holeBoundaryDto = CreateBoundaryWithHoleDto();
        var command = new ConfigureOrchardBoundaryCommand(orchard.Id, holeBoundaryDto, ValidRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchard.Id));
            Assert.That(result.Value.Boundary, Is.Not.Null);
            Assert.That(result.Value.Boundary!.Coordinates, Has.Length.EqualTo(2));
            Assert.That(orchardRepo.OriginalRowVersions[orchard.Id], Is.EqualTo(ValidRowVersionBytes));

            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            var history = historyRepo.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("MemberOrchard"));
            Assert.That(history.EntityId, Is.EqualTo(orchard.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("Boundary"));
            Assert.That(history.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(history.NewValues, Is.EqualTo(JsonSerializer.Serialize(holeBoundaryDto)));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task UT_OBZ_023_ConfigureOrchardBoundaryCommandHandler_AllFailureBranches_ShouldWriteZeroHistory()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var initialBoundary = CreateOrchardPolygon();
        orchard.UpdateBoundary(initialBoundary);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);

        var inactiveOrchard = MemberOrchard.Create("Inactive Orchard", "Ben Tre");
        inactiveOrchard.AssignOwner(ownerId);
        inactiveOrchard.Deactivate("Audit");
        orchardRepo.Orchards.Add(inactiveOrchard);

        var zoneRepo = new FakeZoneRepository();
        var zone = Zone.Create(orchard.Id, "Outside Zone", CreateZonePolygon(105.75, 10.02, 105.85, 10.05));
        zoneRepo.Seed(zone, "ZN-01");

        var historyRepo = new FakeChangeHistoryRepository();
        var handler = new ConfigureOrchardBoundaryCommandHandler(
            orchardRepo,
            zoneRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            TimeProvider.System);
        var foreignHandler = new ConfigureOrchardBoundaryCommandHandler(
            orchardRepo,
            zoneRepo,
            historyRepo,
            new FakeCurrentUser(Guid.NewGuid()),
            TimeProvider.System);

        var missingId = Guid.NewGuid();
        var missingResult = await handler.Handle(
            new ConfigureOrchardBoundaryCommand(missingId, CreateBoundaryDto(), ValidRowVersionBase64),
            CancellationToken.None);

        var foreignResult = await foreignHandler.Handle(
            new ConfigureOrchardBoundaryCommand(orchard.Id, CreateBoundaryDto(), ValidRowVersionBase64),
            CancellationToken.None);

        var inactiveResult = await handler.Handle(
            new ConfigureOrchardBoundaryCommand(inactiveOrchard.Id, CreateBoundaryDto(), ValidRowVersionBase64),
            CancellationToken.None);

        var badRowVersionResult = await handler.Handle(
            new ConfigureOrchardBoundaryCommand(orchard.Id, CreateBoundaryDto(), SevenByteRowVersionBase64),
            CancellationToken.None);

        var invalidGeoResult = await handler.Handle(
            new ConfigureOrchardBoundaryCommand(orchard.Id, new GeoJsonPolygonDto("Polygon", []), ValidRowVersionBase64),
            CancellationToken.None);

        var outsideZonesResult = await handler.Handle(
            new ConfigureOrchardBoundaryCommand(orchard.Id, CreateBoundaryDto(), ValidRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingResult.IsFailure, Is.True);
            Assert.That(missingResult.Error, Is.EqualTo(MemberOrchardErrors.NotFound(missingId)));

            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error, Is.EqualTo(MemberOrchardErrors.NotFound(orchard.Id)));

            Assert.That(inactiveResult.IsFailure, Is.True);
            Assert.That(inactiveResult.Error, Is.EqualTo(MemberOrchardErrors.BoundaryRequiresActiveOrchard));

            Assert.That(badRowVersionResult.IsFailure, Is.True);
            Assert.That(badRowVersionResult.Error.Code, Is.EqualTo(MemberOrchardValidationCodes.RowVersionInvalidFormat));
            Assert.That(badRowVersionResult.Error.Type, Is.EqualTo(ErrorType.Validation));

            Assert.That(invalidGeoResult.IsFailure, Is.True);
            Assert.That(invalidGeoResult.Error, Is.EqualTo(MemberOrchardErrors.InvalidBoundaryGeometry));

            Assert.That(outsideZonesResult.IsFailure, Is.True);
            Assert.That(outsideZonesResult.Error, Is.EqualTo(MemberOrchardErrors.ZonesOutsideCorrectedBoundary));

            Assert.That(orchard.Boundary, Is.SameAs(initialBoundary));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void UT_OBZ_025_CreateZoneCommandValidator_WhenZoneNameExceeds100Chars_ShouldFailWithZoneNameTooLong()
    {
        var validator = new CreateZoneCommandValidator();
        var tooLongName = new string('B', Zone.MaxZoneNameLength + 1);
        var command = new CreateZoneCommand(Guid.NewGuid(), tooLongName, CreateZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.ZoneName)
            .WithErrorCode(ZoneValidationCodes.ZoneNameTooLong);
    }

    [Test]
    public void UT_OBZ_026_CreateZoneCommandValidator_WhenOrchardIdEmpty_ShouldFailWithOrchardIdRequired()
    {
        var validator = new CreateZoneCommandValidator();
        var command = new CreateZoneCommand(Guid.Empty, "Zone A", CreateZoneDto());

        var result = validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
    }

    [Test]
    public async Task UT_OBZ_027_CreateZoneCommandHandler_NameOnlyRequests_ShouldAuditChangedFieldsAndGeneratedCode()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        orchard.UpdateBoundary(CreateOrchardPolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        var historyRepo = new FakeChangeHistoryRepository();
#if NAME_KEY_DROP
        var handler = new CreateZoneCommandHandler(
            orchardRepo,
            zoneRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            TimeProvider.System);
#else
        var handler = new CreateZoneCommandHandler(
            orchardRepo,
            zoneRepo,
            zoneRepo,
            historyRepo,
            new FakeCurrentUser(ownerId),
            TimeProvider.System);
#endif

        var firstResult = await handler.Handle(
            new CreateZoneCommand(orchard.Id, "  Zone One  ", CreateZoneDto()),
            CancellationToken.None);

        var secondZoneDto = new GeoJsonPolygonDto(
            "Polygon",
            [[[105.76, 10.06], [105.79, 10.06], [105.79, 10.09], [105.76, 10.09], [105.76, 10.06]]]);
        var secondResult = await handler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone Auto", secondZoneDto),
            CancellationToken.None);

        Assert.That(firstResult.IsSuccess && secondResult.IsSuccess, Is.True);
#if NAME_KEY_DROP
        Assert.Multiple(() =>
        {
            Assert.That(zoneRepo.LegacyCodes, Is.Empty);
            Assert.That(firstResult.Value.ZoneName, Is.EqualTo("Zone One"));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(2));

            var firstHistory = historyRepo.Histories[0];
            Assert.That(firstHistory.EntityType, Is.EqualTo("Zone"));
            Assert.That(firstHistory.Action, Is.EqualTo("Create"));
            Assert.That(firstHistory.ChangedFields, Is.EqualTo("ZoneName,ZonePolygon"));
            Assert.That(firstHistory.OldValues, Is.Null);
            Assert.That(firstHistory.Reason, Is.Null);
            Assert.That(firstHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(firstHistory.NewValues, Does.Not.Contain("ZoneCode"));

            var secondHistory = historyRepo.Histories[1];
            var expectedSecondNewValues = JsonSerializer.Serialize(new
            {
                secondResult.Value.ZoneName,
                ZonePolygon = secondZoneDto
            });
            Assert.That(secondHistory.ChangedFields, Is.EqualTo("ZoneName,ZonePolygon"));
            Assert.That(secondHistory.NewValues, Is.EqualTo(expectedSecondNewValues));
        });
#else
        var firstCode = zoneRepo.LegacyCodes[firstResult.Value.Id];
        var secondCode = zoneRepo.LegacyCodes[secondResult.Value.Id];
        Assert.Multiple(() =>
        {
            Assert.That(firstCode, Does.Match("^ZN-[0-9A-F]{32}$").And.Not.EqualTo(secondCode));
            Assert.That(firstResult.Value.ZoneName, Is.EqualTo("Zone One"));
            Assert.That(secondCode, Does.Match("^ZN-[0-9A-F]{32}$"));

            Assert.That(historyRepo.Histories, Has.Count.EqualTo(2));

            var firstHistory = historyRepo.Histories[0];
            Assert.That(firstHistory.EntityType, Is.EqualTo("Zone"));
            Assert.That(firstHistory.Action, Is.EqualTo("Create"));
            Assert.That(firstHistory.ChangedFields, Is.EqualTo("ZoneCode,ZoneName,ZonePolygon"));
            Assert.That(firstHistory.OldValues, Is.Null);
            Assert.That(firstHistory.Reason, Is.Null);
            Assert.That(firstHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(firstHistory.NewValues, Does.Contain(firstCode));

            var secondHistory = historyRepo.Histories[1];
            var expectedSecondNewValues = JsonSerializer.Serialize(new
            {
                ZoneCode = secondCode,
                secondResult.Value.ZoneName,
                ZonePolygon = secondZoneDto
            });
            Assert.That(secondHistory.ChangedFields, Is.EqualTo("ZoneCode,ZoneName,ZonePolygon"));
            Assert.That(secondHistory.NewValues, Does.Contain(secondCode));
            Assert.That(secondHistory.NewValues, Is.EqualTo(expectedSecondNewValues));
        });
#endif
    }

    [Test]
    public async Task UT_OBZ_029_CreateZoneCommandHandler_ForeignOwnerInvalidGeoOutsideBoundaryAndOverlap_ShouldFailWithZeroSideEffects()
    {
        var realOwnerId = Guid.NewGuid();
        var foreignUserId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(realOwnerId);
        orchard.UpdateBoundary(CreateOrchardPolygon());

        var existingZone = Zone.Create(orchard.Id, "Existing", CreateZonePolygon(105.71, 10.01, 105.74, 10.04));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(existingZone, "ZN-01");
        var historyRepo = new FakeChangeHistoryRepository();

#if NAME_KEY_DROP
        var foreignHandler = new CreateZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(foreignUserId), TimeProvider.System);
        var foreignResult = await foreignHandler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone 2", CreateZoneDto()),
            CancellationToken.None);

        var ownerHandler = new CreateZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(realOwnerId), TimeProvider.System);
#else
        var foreignHandler = new CreateZoneCommandHandler(
            orchardRepo, zoneRepo, zoneRepo, historyRepo, new FakeCurrentUser(foreignUserId), TimeProvider.System);
        var foreignResult = await foreignHandler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone 2", CreateZoneDto()),
            CancellationToken.None);

        var ownerHandler = new CreateZoneCommandHandler(
            orchardRepo, zoneRepo, zoneRepo, historyRepo, new FakeCurrentUser(realOwnerId), TimeProvider.System);
#endif
        var invalidGeoResult = await ownerHandler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone 3", new GeoJsonPolygonDto("Polygon", [])),
            CancellationToken.None);

        var outsideDto = new GeoJsonPolygonDto(
            "Polygon",
            [[[105.78, 10.08], [105.85, 10.08], [105.85, 10.15], [105.78, 10.15], [105.78, 10.08]]]);
        var outsideResult = await ownerHandler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone 4", outsideDto),
            CancellationToken.None);

        var overlapDto = new GeoJsonPolygonDto(
            "Polygon",
            [[[105.72, 10.02], [105.76, 10.02], [105.76, 10.06], [105.72, 10.06], [105.72, 10.02]]]);
        var overlapResult = await ownerHandler.Handle(
            new CreateZoneCommand(orchard.Id, "Zone 5", overlapDto),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo("MemberOrchard.NotFound"));

            Assert.That(invalidGeoResult.IsFailure, Is.True);
            Assert.That(invalidGeoResult.Error, Is.EqualTo(ZoneErrors.InvalidGeometry));

            Assert.That(outsideResult.IsFailure, Is.True);
            Assert.That(outsideResult.Error, Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary));

            Assert.That(overlapResult.IsFailure, Is.True);
            Assert.That(overlapResult.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));

            Assert.That(zoneRepo.Zones, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public void UT_OBZ_030_UpdateZoneCommandValidator_BoundaryZoneNameTooLongAndWhitespaceRowVersion_ShouldEmitExactCodes()
    {
        var validator = new UpdateZoneCommandValidator();

        var tooLongNameResult = validator.TestValidate(
            new UpdateZoneCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                new string('Z', Zone.MaxZoneNameLength + 1),
                CreateZoneDto(),
                ValidRowVersionBase64));

        var whitespaceRvResult = validator.TestValidate(
            new UpdateZoneCommand(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Zone Name",
                CreateZoneDto(),
                "   "));

        var rvCodes = whitespaceRvResult.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(UpdateZoneCommand.RowVersion), StringComparison.Ordinal))
            .Select(e => e.ErrorCode);

        Assert.Multiple(() =>
        {
            tooLongNameResult.ShouldHaveValidationErrorFor(x => x.ZoneName)
                .WithErrorCode(ZoneValidationCodes.ZoneNameTooLong);

            Assert.That(rvCodes, Is.EquivalentTo(ExpectedZoneRvDoubleRule));
        });
    }

    [Test]
    public async Task UT_OBZ_031_UpdateZoneCommandHandler_WithSelfOverlappingShiftedPolygon_ShouldSucceedAndRecordValues()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        orchard.UpdateBoundary(CreateOrchardPolygon());

        var oldPolygon = CreateZonePolygon(105.71, 10.01, 105.75, 10.05);
        var zone = Zone.Create(orchard.Id, "Old Zone", oldPolygon);
        var expectedOldValues = JsonSerializer.Serialize(new
        {
            zone.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(oldPolygon)
        });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new UpdateZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);

        var shiftedSelfOverlappingDto = new GeoJsonPolygonDto(
            "Polygon",
            [[[105.72, 10.02], [105.77, 10.02], [105.77, 10.06], [105.72, 10.06], [105.72, 10.02]]]);
        var command = new UpdateZoneCommand(
            orchard.Id,
            zone.Id,
            "  Shifted Zone  ",
            shiftedSelfOverlappingDto,
            ValidRowVersionBase64);

        var result = await handler.Handle(command, CancellationToken.None);

        var expectedNewValues = JsonSerializer.Serialize(new
        {
            ZoneName = "Shifted Zone",
            ZonePolygon = shiftedSelfOverlappingDto
        });

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.ZoneName, Is.EqualTo("Shifted Zone"));
            Assert.That(zoneRepo.OriginalRowVersions[zone.Id], Is.EqualTo(ValidRowVersionBytes));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));

            var history = historyRepo.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("Zone"));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("ZoneName,ZonePolygon"));
            Assert.That(history.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(history.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task UT_OBZ_032_UpdateZoneCommandValidatorAndHandler_AllRemainingFailureBranches_ShouldFailCleanly()
    {
        var validator = new UpdateZoneCommandValidator();
        var emptyOrchardResult = validator.TestValidate(
            new UpdateZoneCommand(Guid.Empty, Guid.NewGuid(), "Zone", CreateZoneDto(), ValidRowVersionBase64));
        var emptyZoneResult = validator.TestValidate(
            new UpdateZoneCommand(Guid.NewGuid(), Guid.Empty, "Zone", CreateZoneDto(), ValidRowVersionBase64));
        var lowercaseTypeResult = validator.TestValidate(
            new UpdateZoneCommand(Guid.NewGuid(), Guid.NewGuid(), "Zone", new GeoJsonPolygonDto("polygon", CreateZoneDto().Coordinates), ValidRowVersionBase64));

        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        orchard.UpdateBoundary(CreateOrchardPolygon());

        var otherOrchard = MemberOrchard.Create("Other Orchard", "Ben Tre");
        otherOrchard.AssignOwner(ownerId);
        var noBoundaryOrchard = MemberOrchard.Create("No Boundary", "Ben Tre");
        noBoundaryOrchard.AssignOwner(ownerId);

        var zoneWithRow = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon(105.71, 10.01, 105.74, 10.04));
        zoneWithRow.AddPlantingRow(PlantingRow.Create(
            zoneWithRow.Id,
            "Row 1",
            GeometryFactory4326.CreateLineString([new Coordinate(105.72, 10.02), new Coordinate(105.73, 10.03)])));

        var siblingZone = Zone.Create(orchard.Id, "Zone 2", CreateZonePolygon(105.76, 10.06, 105.79, 10.09));
        var crossOrchardZone = Zone.Create(otherOrchard.Id, "Foreign Zone", CreateZonePolygon());
        var noBoundaryZone = Zone.Create(noBoundaryOrchard.Id, "No Boundary Zone", CreateZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.AddRange([orchard, otherOrchard, noBoundaryOrchard]);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.AddRange([zoneWithRow, siblingZone, crossOrchardZone, noBoundaryZone]);
        var historyRepo = new FakeChangeHistoryRepository();

        var foreignHandler = new UpdateZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(Guid.NewGuid()), TimeProvider.System);
        var handler = new UpdateZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);

        var foreignOwnerRes = await foreignHandler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", CreateZoneDto(), ValidRowVersionBase64), CancellationToken.None);
        var crossOrchardRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, crossOrchardZone.Id, "New", CreateZoneDto(), ValidRowVersionBase64), CancellationToken.None);
        var noBoundaryRes = await handler.Handle(
            new UpdateZoneCommand(noBoundaryOrchard.Id, noBoundaryZone.Id, "New", CreateZoneDto(), ValidRowVersionBase64), CancellationToken.None);
        var badRvRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", CreateZoneDto(), SevenByteRowVersionBase64), CancellationToken.None);
        var invalidGeoRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", new GeoJsonPolygonDto("Polygon", []), ValidRowVersionBase64), CancellationToken.None);
        var outsideRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", new GeoJsonPolygonDto("Polygon", [[[105.72, 10.02], [105.85, 10.02], [105.85, 10.12], [105.72, 10.12], [105.72, 10.02]]]), ValidRowVersionBase64), CancellationToken.None);
        var overlapRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", new GeoJsonPolygonDto("Polygon", [[[105.76, 10.06], [105.79, 10.06], [105.79, 10.09], [105.76, 10.09], [105.76, 10.06]]]), ValidRowVersionBase64), CancellationToken.None);
        var excludeRowRes = await handler.Handle(
            new UpdateZoneCommand(orchard.Id, zoneWithRow.Id, "New", new GeoJsonPolygonDto("Polygon", [[[105.70, 10.00], [105.71, 10.00], [105.71, 10.01], [105.70, 10.01], [105.70, 10.00]]]), ValidRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            emptyOrchardResult.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
            emptyZoneResult.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(ZoneValidationCodes.ZoneIdRequired);
            lowercaseTypeResult.ShouldHaveValidationErrorFor(x => x.ZonePolygon).WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat);

            Assert.That(foreignOwnerRes.Error.Code, Is.EqualTo("MemberOrchard.NotFound"));
            Assert.That(crossOrchardRes.Error.Code, Is.EqualTo("Zone.NotFound"));
            Assert.That(noBoundaryRes.Error, Is.EqualTo(ZoneErrors.OrchardBoundaryRequired));
            Assert.That(badRvRes.Error.Code, Is.EqualTo(ZoneValidationCodes.RowVersionInvalidFormat));
            Assert.That(invalidGeoRes.Error, Is.EqualTo(ZoneErrors.InvalidGeometry));
            Assert.That(outsideRes.Error, Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary));
            Assert.That(overlapRes.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));
            Assert.That(excludeRowRes.Error, Is.EqualTo(ZoneErrors.DoesNotContainAllPlantingRows));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_OBZ_033_DeleteZoneCommandHandler_WhenValid_ShouldAuditNullFieldsAndReason()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new DeleteZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
        var result = await handler.Handle(
            new DeleteZoneCommand(orchard.Id, zone.Id, ValidRowVersionBase64), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(zoneRepo.OriginalRowVersions[zone.Id], Is.EqualTo(ValidRowVersionBytes));
            Assert.That(zoneRepo.Zones, Is.Empty);
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));

            var history = historyRepo.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("Zone"));
            Assert.That(history.EntityId, Is.EqualTo(zone.Id));
            Assert.That(history.Action, Is.EqualTo("Delete"));
            Assert.That(history.ChangedFields, Is.Null);
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.NewValues, Is.Null);
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task UT_OBZ_034_DeleteZoneCommandValidatorAndHandler_AllRemainingFailureBranches_ShouldFailAndKeepZone()
    {
        var validator = new DeleteZoneCommandValidator();
        var emptyOrchardRes = validator.TestValidate(new DeleteZoneCommand(Guid.Empty, Guid.NewGuid(), ValidRowVersionBase64));
        var emptyZoneRes = validator.TestValidate(new DeleteZoneCommand(Guid.NewGuid(), Guid.Empty, ValidRowVersionBase64));
        var whitespaceRvRes = validator.TestValidate(new DeleteZoneCommand(Guid.NewGuid(), Guid.NewGuid(), "   "));

        var rvCodes = whitespaceRvRes.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(DeleteZoneCommand.RowVersion), StringComparison.Ordinal))
            .Select(e => e.ErrorCode);

        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var otherOrchard = MemberOrchard.Create("Other Orchard", "Ben Tre");
        otherOrchard.AssignOwner(ownerId);

        var zoneWithRow = Zone.Create(orchard.Id, "Zone With Row", CreateZonePolygon());
        zoneWithRow.AddPlantingRow(PlantingRow.Create(zoneWithRow.Id, "Row 1", CreateRowLine()));
        var crossOrchardZone = Zone.Create(otherOrchard.Id, "Cross Orchard", CreateZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.AddRange([orchard, otherOrchard]);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.AddRange([zoneWithRow, crossOrchardZone]);
        var historyRepo = new FakeChangeHistoryRepository();

        var foreignHandler = new DeleteZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(Guid.NewGuid()), TimeProvider.System);
        var handler = new DeleteZoneCommandHandler(
            orchardRepo, zoneRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);

        var foreignOwnerRes = await foreignHandler.Handle(new DeleteZoneCommand(orchard.Id, zoneWithRow.Id, ValidRowVersionBase64), CancellationToken.None);
        var crossOrchardRes = await handler.Handle(new DeleteZoneCommand(orchard.Id, crossOrchardZone.Id, ValidRowVersionBase64), CancellationToken.None);
        var badRvRes = await handler.Handle(new DeleteZoneCommand(orchard.Id, zoneWithRow.Id, SevenByteRowVersionBase64), CancellationToken.None);
        var hasRowsRes = await handler.Handle(new DeleteZoneCommand(orchard.Id, zoneWithRow.Id, ValidRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            emptyOrchardRes.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
            emptyZoneRes.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(ZoneValidationCodes.ZoneIdRequired);
            Assert.That(rvCodes, Is.EquivalentTo(ExpectedZoneRvDoubleRule));

            Assert.That(foreignOwnerRes.Error.Code, Is.EqualTo("MemberOrchard.NotFound"));
            Assert.That(crossOrchardRes.Error.Code, Is.EqualTo("Zone.NotFound"));
            Assert.That(badRvRes.Error.Code, Is.EqualTo(ZoneValidationCodes.RowVersionInvalidFormat));
            Assert.That(hasRowsRes.Error, Is.EqualTo(ZoneErrors.CannotDeleteWithRows));

            Assert.That(zoneRepo.Zones, Has.Count.EqualTo(2));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_OBZ_035_GetZoneByIdQueryHandler_WhenValid_ShouldReturnZoneDtoAndErrorNone()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var expectedDto = new ZoneDto(zoneId, orchardId, "Zone Alpha", CreateZoneDto(), ValidRowVersionBase64);
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneResponse = expectedDto
        };
        var handler = new GetZoneByIdQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(new GetZoneByIdQuery(orchardId, zoneId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Error, Is.EqualTo(Error.None));
            Assert.That(result.Value, Is.EqualTo(expectedDto));
            Assert.That(result.Value.Id, Is.EqualTo(zoneId));
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.ZoneName, Is.EqualTo("Zone Alpha"));
        });
    }

    [Test]
    public void UT_OBZ_036_GetZonesPagedQueryValidator_InclusiveBoundsOverflowAndEmptyOrchardId_ShouldValidateCorrectly()
    {
        var validator = new GetZonesPagedQueryValidator();
        var maxValidPageForSize100 = (int.MaxValue / 100) + 1;

        var minPass = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), 1, 1));
        var maxSizePass = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), 1, 100));
        var maxOffsetPass = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), maxValidPageForSize100, 100));

        var emptyOrchardFail = validator.TestValidate(new GetZonesPagedQuery(Guid.Empty, 1, 10));
        var pageZeroFail = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), 0, 10));
        var pageNegativeFail = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), -1, 10));
        var overflowFail = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), maxValidPageForSize100 + 1, 100));
        var sizeZeroFail = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), 1, 0));
        var size101Fail = validator.TestValidate(new GetZonesPagedQuery(Guid.NewGuid(), 1, 101));

        Assert.Multiple(() =>
        {
            minPass.ShouldNotHaveAnyValidationErrors();
            maxSizePass.ShouldNotHaveAnyValidationErrors();
            maxOffsetPass.ShouldNotHaveAnyValidationErrors();

            emptyOrchardFail.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(ZoneValidationCodes.OrchardIdRequired);
            pageZeroFail.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
            pageNegativeFail.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
            overflowFail.ShouldHaveValidationErrorFor(x => x.PageNumber).WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
            sizeZeroFail.ShouldHaveValidationErrorFor(x => x.PageSize).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
            size101Fail.ShouldHaveValidationErrorFor(x => x.PageSize).WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
        });
    }

    [Test]
    public void UT_PLR_009_GeoJsonLineStringParser_With8Decimal3SegmentLine_ShouldRoundTripViaToGeoJsonAndIsValid()
    {
        var dto = new GeoJsonLineStringDto(
            "LineString",
            [
                [105.72000001, 10.02000001],
                [105.73000002, 10.03000002],
                [105.74000003, 10.04000003],
                [105.75000004, 10.05000004]
            ]);

        var parsed = GeoJsonLineStringParser.TryParseLineString(dto, out var line, out var error);
        var valid = GeoJsonLineStringParser.IsValidGeoJson(dto);
        var roundTrip = GeoJsonLineStringParser.ToGeoJson(line);

        Assert.That(line, Is.Not.Null);
        Assert.That(roundTrip, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(parsed, Is.True);
            Assert.That(error, Is.Null);
            Assert.That(valid, Is.True);
            Assert.That(line!.SRID, Is.EqualTo(4326));
            Assert.That(line.NumPoints, Is.EqualTo(4));

            Assert.That(roundTrip!.Type, Is.EqualTo("LineString"));
            Assert.That(roundTrip.Coordinates, Has.Length.EqualTo(4));
            Assert.That(roundTrip.Coordinates[0][0], Is.EqualTo(105.72000001));
            Assert.That(roundTrip.Coordinates[0][1], Is.EqualTo(10.02000001));
            Assert.That(roundTrip.Coordinates[3][0], Is.EqualTo(105.75000004));
            Assert.That(roundTrip.Coordinates[3][1], Is.EqualTo(10.05000004));
        });
    }

    [Test]
    public void UT_PLR_010_GeoJsonLineStringParser_Wgs84ExactExtremesAndOutOfBounds_ShouldValidateCorrectly()
    {
        var extremeDto = new GeoJsonLineStringDto("LineString", [[-180.0, -90.0], [180.0, 90.0]]);
        GeoJsonLineStringDto[] outOfRangeDtos =
        [
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02], [180.0001, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02], [-180.0001, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02], [105.74, 90.0001]]),
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02], [105.74, -90.0001]])
        ];

        var extremeOk = GeoJsonLineStringParser.TryParseLineString(extremeDto, out var extremeLine, out var extremeErr);

        Assert.Multiple(() =>
        {
            Assert.That(extremeOk, Is.True);
            Assert.That(extremeLine, Is.Not.Null);
            Assert.That(extremeErr, Is.Null);
            Assert.That(GeoJsonLineStringParser.IsValidGeoJson(extremeDto), Is.True);

            foreach (var bad in outOfRangeDtos)
            {
                Assert.That(GeoJsonLineStringParser.TryParseLineString(bad, out var line, out var err), Is.False);
                Assert.That(line, Is.Null);
                Assert.That(err, Is.Not.Null);
                Assert.That(GeoJsonLineStringParser.IsValidGeoJson(bad), Is.False);
            }
        });
    }

    [Test]
    public void UT_PLR_011_GeoJsonLineStringParser_InvalidTypesPosLengthsNonFiniteAndEmptyFromLineString_ShouldFailOrReturnNull()
    {
        GeoJsonLineStringDto[] invalidDtos =
        [
            new GeoJsonLineStringDto("LINESTRING", [[105.72, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("linestring", [[105.72, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("Polygon", [[105.72, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02, 0.0], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[double.NaN, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[double.PositiveInfinity, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72, double.NegativeInfinity], [105.74, 10.04]])
        ];

        Assert.Multiple(() =>
        {
            foreach (var invalid in invalidDtos)
            {
                Assert.That(GeoJsonLineStringParser.TryParseLineString(invalid, out var line, out var err), Is.False);
                Assert.That(line, Is.Null);
                Assert.That(err, Is.Not.Null);
                Assert.That(GeoJsonLineStringParser.IsValidGeoJson(invalid), Is.False);
            }

            Assert.That(GeoJsonLineStringParser.FromLineString(null), Is.Null);
            Assert.That(GeoJsonLineStringParser.FromLineString(GeometryFactory4326.CreateLineString([])), Is.Null);
            Assert.That(GeoJsonLineStringParser.ToGeoJson(null), Is.Null);
        });
    }

    [Test]
    public void UT_PLR_014_CreatePlantingRowCommandValidator_PaddedExactMaxLengths_ShouldPassValidation()
    {
        var validator = new CreatePlantingRowCommandValidator();
        var paddedMaxName = $"  {new string('N', PlantingRow.MaxRowNameLength)}  ";
        var command = new CreatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            paddedMaxName,
            CreateLineDto());

        var result = validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void UT_PLR_015_CreatePlantingRowCommandValidator_MalformedLineVariants_ShouldFailWithInvalidFormat()
    {
        var validator = new CreatePlantingRowCommandValidator();
        GeoJsonLineStringDto[] invalidGeos =
        [
            new GeoJsonLineStringDto("Point", [[105.72, 10.02], [105.74, 10.04]]),
            new GeoJsonLineStringDto("LineString", [[105.72, 10.02]]),
            new GeoJsonLineStringDto("LineString", [[185.0, 10.02], [105.74, 10.04]])
        ];

        Assert.Multiple(() =>
        {
            foreach (var invalidGeo in invalidGeos)
            {
                var result = validator.TestValidate(
                    new CreatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), "Row 1", invalidGeo));
                result.ShouldHaveValidationErrorFor(x => x.RowLineGeometry)
                    .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
            }
        });
    }

    [Test]
    public async Task UT_PLR_016_CreatePlantingRowCommandHandler_WithSurroundingWhitespace_ShouldNormalizeAndRecordCreateAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new CreatePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
        var lineDto = CreateLineDto();
        var command = new CreatePlantingRowCommand(orchard.Id, zone.Id, "  Main Row  ", lineDto);

        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
#if NAME_KEY_DROP
        var expectedNewValues = JsonSerializer.Serialize(new
        {
            RowName = "Main Row",
            RowLineGeometry = lineDto
        });
#else
        var generatedCode = rowRepo.LegacyCodes[result.Value.Id];
        var expectedNewValues = JsonSerializer.Serialize(new
        {
            RowCode = generatedCode,
            RowName = "Main Row",
            RowLineGeometry = lineDto
        });
#endif

        var committedRowVersion = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88 };
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(rowRepo.PlantingRows[0], committedRowVersion);

        Assert.Multiple(() =>
        {
#if NAME_KEY_DROP
            Assert.That(rowRepo.LegacyCodes, Is.Empty);
#else
            Assert.That(generatedCode, Does.Match("^ROW_[0-9A-F]{32}$"));
#endif
            Assert.That(result.Value.RowName, Is.EqualTo("Main Row"));
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(committedRowVersion)));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));

            var history = historyRepo.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("PlantingRow"));
            Assert.That(history.Action, Is.EqualTo("Create"));
#if NAME_KEY_DROP
            Assert.That(history.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
#else
            Assert.That(history.ChangedFields, Is.EqualTo("RowCode,RowName,RowLineGeometry"));
#endif
            Assert.That(history.OldValues, Is.Null);
            Assert.That(history.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public void UT_PLR_020_UpdatePlantingRowCommandValidator_PaddedMaxRowNameTooLongAndWhitespaceRowVersion_ShouldValidateCorrectly()
    {
        var validator = new UpdatePlantingRowCommandValidator();

        var paddedMaxPass = validator.TestValidate(new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            $"  {new string('R', PlantingRow.MaxRowNameLength)}  ",
            CreateLineDto(),
            ValidRowVersionBase64));

        var tooLongFail = validator.TestValidate(new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            new string('R', PlantingRow.MaxRowNameLength + 1),
            CreateLineDto(),
            ValidRowVersionBase64));

        var whitespaceRvFail = validator.TestValidate(new UpdatePlantingRowCommand(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Row Name",
            CreateLineDto(),
            "   "));

        var rvCodes = whitespaceRvFail.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(UpdatePlantingRowCommand.RowVersion), StringComparison.Ordinal))
            .Select(e => e.ErrorCode);

        Assert.Multiple(() =>
        {
            paddedMaxPass.ShouldNotHaveAnyValidationErrors();
            tooLongFail.ShouldHaveValidationErrorFor(x => x.RowName).WithErrorCode(PlantingRowValidationCodes.RowNameTooLong);
            Assert.That(rvCodes, Is.EquivalentTo(ExpectedPlantingRowRvDoubleRule));
        });
    }

    [Test]
    public void UT_PLR_021_UpdatePlantingRowCommandValidator_RequiredAndFormatAbnormalCases_ShouldEmitExactCodes()
    {
        var validator = new UpdatePlantingRowCommandValidator();

        var emptyOrchard = validator.TestValidate(new UpdatePlantingRowCommand(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), "Row", CreateLineDto(), ValidRowVersionBase64));
        var emptyZone = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), "Row", CreateLineDto(), ValidRowVersionBase64));
        var emptyRow = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, "Row", CreateLineDto(), ValidRowVersionBase64));
        var nullName = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null!, CreateLineDto(), ValidRowVersionBase64));
        var blankName = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "   ", CreateLineDto(), ValidRowVersionBase64));
        var nullGeo = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", null!, ValidRowVersionBase64));
        var badGeoType = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", new GeoJsonLineStringDto("Point", [[105.72, 10.02], [105.74, 10.04]]), ValidRowVersionBase64));
        var shortGeo = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", new GeoJsonLineStringDto("LineString", [[105.72, 10.02]]), ValidRowVersionBase64));
        var outOfRangeGeo = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", new GeoJsonLineStringDto("LineString", [[181.0, 10.02], [105.74, 10.04]]), ValidRowVersionBase64));
        var nullRv = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", CreateLineDto(), null!));
        var emptyRv = validator.TestValidate(new UpdatePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Row", CreateLineDto(), string.Empty));

        Assert.Multiple(() =>
        {
            emptyOrchard.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
            emptyZone.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
            emptyRow.ShouldHaveValidationErrorFor(x => x.RowId).WithErrorCode(PlantingRowValidationCodes.RowIdRequired);
            nullName.ShouldHaveValidationErrorFor(x => x.RowName).WithErrorCode(PlantingRowValidationCodes.RowNameRequired);
            blankName.ShouldHaveValidationErrorFor(x => x.RowName).WithErrorCode(PlantingRowValidationCodes.RowNameRequired);
            nullGeo.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired);
            badGeoType.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
            shortGeo.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
            outOfRangeGeo.ShouldHaveValidationErrorFor(x => x.RowLineGeometry).WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat);
            nullRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(PlantingRowValidationCodes.RowVersionRequired);
            emptyRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(PlantingRowValidationCodes.RowVersionRequired);

            Assert.That(emptyRv.Errors.Where(e => string.Equals(e.PropertyName, nameof(UpdatePlantingRowCommand.RowVersion), StringComparison.Ordinal)).Select(e => e.ErrorCode),
                Is.EquivalentTo(ExpectedPlantingRowRvRequiredOnly));
        });
    }

    [Test]
    public async Task UT_PLR_022_UpdatePlantingRowCommandHandler_ShouldPreserveRowCodeSetHasFarPositionsAndRecordAuditValues()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Old Row", CreateRowLine());
        var nearPos = PlantPosition.Create(row.Id, 1, GeometryFactory4326.CreatePoint(new Coordinate(105.73, 10.03)));
        var farPos = PlantPosition.Create(row.Id, 2, GeometryFactory4326.CreatePoint(new Coordinate(105.731, 10.031)));
        row.AddPosition(nearPos);
        row.AddPosition(farPos);

        var expectedOldValues = JsonSerializer.Serialize(new
        {
            row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)
        });

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");
        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator
        {
            Response = Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([
                new PlantPositionDistanceResult(nearPos.Id, nearPos.PositionCode, nearPos.Coordinates, 0.5, false),
                new PlantPositionDistanceResult(farPos.Id, farPos.PositionCode, farPos.Coordinates, 2.75, true)
            ])
        };

        var handler = new UpdatePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, new FakeCurrentUser(ownerId), TimeProvider.System);
        var updatedLineDto = new GeoJsonLineStringDto("LineString", [[105.722, 10.022], [105.742, 10.042]]);
        var result = await handler.Handle(
            new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "  Updated Row  ", updatedLineDto, ValidRowVersionBase64),
            CancellationToken.None);

        var expectedNewValues = JsonSerializer.Serialize(new
        {
            RowName = "Updated Row",
            RowLineGeometry = updatedLineDto
        });

        Assert.That(result.IsSuccess, Is.True);
        var postCommitRowVersion = new byte[] { 21, 22, 23, 24, 25, 26, 27, 28 };
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!
            .SetValue(row, postCommitRowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.Id, Is.EqualTo(row.Id));
#if !NAME_KEY_DROP
            Assert.That(rowRepo.GetTrackedCode(row), Is.EqualTo("ROW-01"));
#endif
            Assert.That(result.Value.RowName, Is.EqualTo("Updated Row"));
            Assert.That(result.Value.HasFarPositions, Is.True);
            Assert.That(result.Value.FarPositions, Has.Count.EqualTo(1));
            Assert.That(rowRepo.OriginalRowVersions[row.Id], Is.EqualTo(ValidRowVersionBytes));
            Assert.That(result.Value.RowVersion, Is.EqualTo(RowVersionHelper.ToBase64(postCommitRowVersion)));

            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            var history = historyRepo.Histories[0];
            Assert.That(history.EntityType, Is.EqualTo("PlantingRow"));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("RowName,RowLineGeometry"));
            Assert.That(history.OldValues, Is.EqualTo(expectedOldValues));
            Assert.That(history.NewValues, Is.EqualTo(expectedNewValues));
            Assert.That(history.NewValues, Does.Not.Contain("RowCode"));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
        });
    }

    [Test]
    public async Task UT_PLR_023_UpdatePlantingRowCommandHandler_ShouldRoundFarPositionDistancesToFourDecimalsToEven()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
        var pos1 = PlantPosition.Create(row.Id, 1, GeometryFactory4326.CreatePoint(new Coordinate(105.73, 10.03)));
        var pos2 = PlantPosition.Create(row.Id, 2, GeometryFactory4326.CreatePoint(new Coordinate(105.731, 10.031)));
        var pos3 = PlantPosition.Create(row.Id, 3, GeometryFactory4326.CreatePoint(new Coordinate(105.732, 10.032)));
        row.AddPosition(pos1);
        row.AddPosition(pos2);
        row.AddPosition(pos3);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");
        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new FakeGeodeticDistanceCalculator
        {
            Response = Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([
                new PlantPositionDistanceResult(pos1.Id, pos1.PositionCode, pos1.Coordinates, 2.00004, true),
                new PlantPositionDistanceResult(pos2.Id, pos2.PositionCode, pos2.Coordinates, 3.12345, true),
                new PlantPositionDistanceResult(pos3.Id, pos3.PositionCode, pos3.Coordinates, 3.12355, true)
            ])
        };

        var handler = new UpdatePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, new FakeCurrentUser(ownerId), TimeProvider.System);
        var result = await handler.Handle(
            new UpdatePlantingRowCommand(orchard.Id, zone.Id, row.Id, "Row 1 Updated", CreateLineDto(), ValidRowVersionBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.HasFarPositions, Is.True);
            Assert.That(result.Value.FarPositions, Has.Count.EqualTo(3));
            Assert.That(result.Value.FarPositions[0].DistanceMeters, Is.EqualTo(2.0));
            Assert.That(result.Value.FarPositions[1].DistanceMeters, Is.EqualTo(3.1234));
            Assert.That(result.Value.FarPositions[2].DistanceMeters, Is.EqualTo(3.1236));
        });
    }

    [Test]
    public async Task UT_PLR_024_UpdatePlantingRowCommandHandler_WhenZoneIsNullOnOwnedOrchard_ShouldReturnZoneNotFoundWithoutCallingCalculator()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        var rowRepo = new FakePlantingRowRepository();
        var historyRepo = new FakeChangeHistoryRepository();
        var calculator = new TrackingGeodeticDistanceCalculator();

        var handler = new UpdatePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, historyRepo, calculator, new FakeCurrentUser(ownerId), TimeProvider.System);
        var missingZoneId = Guid.NewGuid();
        var result = await handler.Handle(
            new UpdatePlantingRowCommand(orchard.Id, missingZoneId, Guid.NewGuid(), "Row", CreateLineDto(), ValidRowVersionBase64),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(ZoneErrors.NotFound(missingZoneId)));
            Assert.That(calculator.CallCount, Is.EqualTo(0));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_PLR_026_DeletePlantingRowCommandHandler_WhenValid_ShouldSetReasonNullOnDeleteAudit()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.Seed(row, "ROW-01");
        var historyRepo = new FakeChangeHistoryRepository();

#if NAME_KEY_DROP
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#else
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), rowRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#endif
        var result = await handler.Handle(
            new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersionBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories[0].Action, Is.EqualTo("Delete"));
            Assert.That(historyRepo.Histories[0].NewValues, Is.Null);
            Assert.That(historyRepo.Histories[0].Reason, Is.Null);
        });
    }

    [Test]
    public void UT_PLR_027_DeletePlantingRowCommandValidator_RowVersionBoundaries_ShouldEmitExactCodes()
    {
        var validator = new DeletePlantingRowCommandValidator();

        var nullRv = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null!));
        var emptyRv = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), string.Empty));
        var whitespaceRv = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "   "));
        var sevenByteRv = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), SevenByteRowVersionBase64));
        var nineByteRv = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), NineByteRowVersionBase64));

        var whitespaceCodes = whitespaceRv.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(DeletePlantingRowCommand.RowVersion), StringComparison.Ordinal))
            .Select(e => e.ErrorCode);

        Assert.Multiple(() =>
        {
            Assert.That(nullRv.Errors.Where(e => string.Equals(e.PropertyName, nameof(DeletePlantingRowCommand.RowVersion), StringComparison.Ordinal)).Select(e => e.ErrorCode),
                Is.EquivalentTo(ExpectedPlantingRowRvRequiredOnly));
            Assert.That(emptyRv.Errors.Where(e => string.Equals(e.PropertyName, nameof(DeletePlantingRowCommand.RowVersion), StringComparison.Ordinal)).Select(e => e.ErrorCode),
                Is.EquivalentTo(ExpectedPlantingRowRvRequiredOnly));

            Assert.That(whitespaceCodes, Is.EquivalentTo(ExpectedPlantingRowRvDoubleRule));

            sevenByteRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(PlantingRowValidationCodes.RowVersionInvalidFormat);
            nineByteRv.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(PlantingRowValidationCodes.RowVersionInvalidFormat);
        });
    }

    [Test]
    public void UT_PLR_028_DeletePlantingRowCommandValidator_EmptyRouteIds_ShouldEmitRequiredCodes()
    {
        var validator = new DeletePlantingRowCommandValidator();

        var emptyOrchard = validator.TestValidate(new DeletePlantingRowCommand(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), ValidRowVersionBase64));
        var emptyZone = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), ValidRowVersionBase64));
        var emptyRow = validator.TestValidate(new DeletePlantingRowCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, ValidRowVersionBase64));

        Assert.Multiple(() =>
        {
            emptyOrchard.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
            emptyZone.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
            emptyRow.ShouldHaveValidationErrorFor(x => x.RowId).WithErrorCode(PlantingRowValidationCodes.RowIdRequired);
        });
    }

    [Test]
    public async Task UT_PLR_029_DeletePlantingRowCommandHandler_WhenZoneNullOrRowNull_ShouldReturnExactNotFoundErrors()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository();
        var preservedRow = PlantingRow.Create(zone.Id, "Preserved Row", CreateRowLine());
        rowRepo.Seed(preservedRow, "ROW-KEEP");
        var historyRepo = new FakeChangeHistoryRepository();

#if NAME_KEY_DROP
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#else
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), rowRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#endif

        var missingZoneId = Guid.NewGuid();
        var zoneNullResult = await handler.Handle(
            new DeletePlantingRowCommand(orchard.Id, missingZoneId, preservedRow.Id, ValidRowVersionBase64), CancellationToken.None);

        var missingRowId = Guid.NewGuid();
        var rowNullResult = await handler.Handle(
            new DeletePlantingRowCommand(orchard.Id, zone.Id, missingRowId, ValidRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(zoneNullResult.IsFailure, Is.True);
            Assert.That(zoneNullResult.Error, Is.EqualTo(ZoneErrors.NotFound(missingZoneId)));

            Assert.That(rowNullResult.IsFailure, Is.True);
            Assert.That(rowNullResult.Error, Is.EqualTo(PlantingRowErrors.NotFound(missingRowId)));

            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_PLR_030_DeletePlantingRowCommandHandler_WhenRowHasBothPositionsAndHistory_ShouldPrioritizeCannotDeleteWithPositions()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard Alpha", "Ben Tre");
        orchard.AssignOwner(ownerId);
        var zone = Zone.Create(orchard.Id, "Zone A", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
        row.AddPosition(PlantPosition.Create(row.Id, 1, GeometryFactory4326.CreatePoint(new Coordinate(105.73, 10.03))));

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Seed(zone, "ZN-01");
        var rowRepo = new FakePlantingRowRepository { HasHistoryResponse = true };
        rowRepo.Seed(row, "ROW-01");
        var historyRepo = new FakeChangeHistoryRepository();

#if NAME_KEY_DROP
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#else
        var handler = new DeletePlantingRowCommandHandler(
            orchardRepo, zoneRepo, rowRepo, new FakePlantPositionRepository(), rowRepo, historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);
#endif
        var result = await handler.Handle(
            new DeletePlantingRowCommand(orchard.Id, zone.Id, row.Id, ValidRowVersionBase64), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions));
            Assert.That(rowRepo.PlantingRows, Has.Count.EqualTo(1));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task UT_PLR_031_GetPlantingRowsQuery_DefaultsAndValidHandler_ShouldUsePageNumber1AndPageSize10()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var defaultQuery = new GetPlantingRowsQuery(orchardId, zoneId);
        var dto = new PlantingRowDto(Guid.NewGuid(), zoneId, "Row 1", CreateLineDto(), ValidRowVersionBase64);
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            ZoneBelongsToOrchardResult = true,
            PlantingRowsPagedResponse = new PaginatedList<PlantingRowDto>([dto], 1, defaultQuery.PageNumber, defaultQuery.PageSize)
        };
        var handler = new GetPlantingRowsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(defaultQuery, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(defaultQuery.PageNumber, Is.EqualTo(1));
            Assert.That(defaultQuery.PageSize, Is.EqualTo(10));
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Metadata.PageSize, Is.EqualTo(10));
            Assert.That(result.Value.Items, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void UT_PLR_032_GetPlantingRowsQueryValidator_InclusiveBoundsAndOffsetOverflow_ShouldValidateCorrectly()
    {
        var validator = new GetPlantingRowsQueryValidator();
        var maxValidPage = (int.MaxValue / 100) + 1;

        var minPass = validator.TestValidate(new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, 1));
        var maxPass = validator.TestValidate(new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), 1, 100));
        var maxOffsetPass = validator.TestValidate(new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), maxValidPage, 100));

        var overflowIntMax = validator.TestValidate(new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), int.MaxValue, 2));
        var overflowNextPage = validator.TestValidate(new GetPlantingRowsQuery(Guid.NewGuid(), Guid.NewGuid(), maxValidPage + 1, 100));

        Assert.Multiple(() =>
        {
            minPass.ShouldNotHaveAnyValidationErrors();
            maxPass.ShouldNotHaveAnyValidationErrors();
            maxOffsetPass.ShouldNotHaveAnyValidationErrors();

            overflowIntMax.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
            overflowNextPage.ShouldHaveValidationErrorFor(x => x.PageNumber)
                .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
        });
    }

    [Test]
    public async Task UT_PLR_035_GetPlantingRowByIdValidatorAndHandler_EmptyIdsAndNotFoundBranches_ShouldFailWithExactErrors()
    {
        var validator = new GetPlantingRowByIdQueryValidator();
        var emptyOrchardVal = validator.TestValidate(new GetPlantingRowByIdQuery(Guid.Empty, Guid.NewGuid(), Guid.NewGuid()));
        var emptyZoneVal = validator.TestValidate(new GetPlantingRowByIdQuery(Guid.NewGuid(), Guid.Empty, Guid.NewGuid()));
        var emptyRowVal = validator.TestValidate(new GetPlantingRowByIdQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty));

        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();

        var unownedOrchardHandler = new GetPlantingRowByIdQueryHandler(
            new FakeOrchardQueries { OrchardBelongsToOwnerResult = false },
            new FakeCurrentUser(Guid.NewGuid()));
        var unownedZoneHandler = new GetPlantingRowByIdQueryHandler(
            new FakeOrchardQueries { OrchardBelongsToOwnerResult = true, ZoneBelongsToOrchardResult = false },
            new FakeCurrentUser(Guid.NewGuid()));

        var unownedOrchardResult = await unownedOrchardHandler.Handle(
            new GetPlantingRowByIdQuery(orchardId, zoneId, rowId), CancellationToken.None);
        var unownedZoneResult = await unownedZoneHandler.Handle(
            new GetPlantingRowByIdQuery(orchardId, zoneId, rowId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            emptyOrchardVal.ShouldHaveValidationErrorFor(x => x.OrchardId).WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired);
            emptyZoneVal.ShouldHaveValidationErrorFor(x => x.ZoneId).WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired);
            emptyRowVal.ShouldHaveValidationErrorFor(x => x.RowId).WithErrorCode(PlantingRowValidationCodes.RowIdRequired);

            Assert.That(unownedOrchardResult.IsFailure, Is.True);
            Assert.That(unownedOrchardResult.Error, Is.EqualTo(MemberOrchardErrors.NotFound(orchardId)));

            Assert.That(unownedZoneResult.IsFailure, Is.True);
            Assert.That(unownedZoneResult.Error, Is.EqualTo(ZoneErrors.NotFound(zoneId)));
        });
    }

    private sealed class TrackingGeodeticDistanceCalculator : IGeodeticDistanceCalculator
    {
        public int CallCount { get; private set; }

        public Task<Result<IReadOnlyList<PlantPositionDistanceResult>>> CalculateDistancesAsync(
            LineString rowLineGeometry,
            IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)> positions,
            CancellationToken ct = default)
        {
            CallCount++;
            return Task.FromResult(Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([]));
        }
    }
}
