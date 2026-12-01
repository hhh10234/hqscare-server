using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.OrchardMap.Queries.GetOrchardMap;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;
using HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;
using HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Commands.RegisterPlants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using MapGeoJsonLineStringDto = HQSCare.Application.Features.OrchardMap.DTOs.GeoJsonLineStringDto;
using MapGeoJsonPointDto = HQSCare.Application.Features.OrchardMap.DTOs.GeoJsonPointDto;
using MapGeoJsonPolygonDto = HQSCare.Application.Features.OrchardMap.DTOs.GeoJsonPolygonDto;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU2PositionsMapSearchRegParityGapTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] _rowVersionA = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _rowVersionB = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _fixedUtcNow = new(2026, 11, 6, 3, 0, 0, TimeSpan.Zero); // 10:00 UTC+7
    private static readonly DateOnly _fixedVnToday = new(2026, 11, 6);
    private static readonly DateOnly _defaultPlantingDate = new(2026, 11, 1);

    private static readonly MapGeoJsonPolygonDto _mapBoundaryDto = new(
        "Polygon",
        [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private static readonly OrchardObjectType[] _searchAllTypes =
        [OrchardObjectType.Zone, OrchardObjectType.Row, OrchardObjectType.Position, OrchardObjectType.Plant];

    private static readonly int[] _nonPositiveCounts = [0, -1];
    private static readonly double[] _outOfRangeLatitudes = [-91.0, 91.0];
    private static readonly double[] _nonFiniteDoubles = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
    private static readonly string?[] _blankNullableStrings = [null, string.Empty, "   "];
    private static readonly string[] _blankNonNullStrings = [string.Empty, "   "];
    private static readonly PlantLifecycleStatus[] _nonActiveStatuses =
        [PlantLifecycleStatus.Dead, PlantLifecycleStatus.Removed, PlantLifecycleStatus.Ended];

    private static readonly string[] _generateModeDuplicateErrorCodes =
        [PlantPositionValidationCodes.ModeInvalid, PlantPositionValidationCodes.ModeInvalid];

    private static readonly string[] _snapshotTokenMissingErrorCodes =
        [PlantPositionValidationCodes.LayoutSnapshotTokenRequired, PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat];

    private static readonly string[] _rowVersionMissingErrorCodes =
        [PlantPositionValidationCodes.RowVersionRequired, PlantPositionValidationCodes.RowVersionInvalidFormat];

    private static readonly string[] _longitudeDualErrorCodes =
        [PlantPositionValidationCodes.CoordinatesInvalidFormat, PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange];

    private static readonly string[] _latitudeDualErrorCodes =
        [PlantPositionValidationCodes.CoordinatesInvalidFormat, PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange];

    private static readonly string[] _positionIdsNullErrorCodes =
        [RegisterPlantsValidationCodes.PositionIdsRequired, RegisterPlantsValidationCodes.PositionIdsEmpty];

    private static readonly string[] _confirmationTokenBlankErrorCodes =
        [RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired, RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid];

    private static Polygon CreateZonePolygon(double minX = 105.0, double minY = 10.0, double maxX = 106.0, double maxY = 11.0) =>
        _geometryFactory.CreatePolygon(
        [
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static LineString CreateRowLine(double x1 = 105.2, double y1 = 10.2, double x2 = 105.8, double y2 = 10.8) =>
        _geometryFactory.CreateLineString([new Coordinate(x1, y1), new Coordinate(x2, y2)]);

    private static Polygon CreateZoneWithHolePolygon()
    {
        var outerShell = _geometryFactory.CreateLinearRing(
        [
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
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

    private static void SetId(BaseEntity entity, Guid id) =>
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(entity, id);

    private static void SetZoneRowVersion(Zone zone, byte[] rv) =>
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!.SetValue(zone, rv);

    private static void SetRowRowVersion(PlantingRow row, byte[] rv) =>
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!.SetValue(row, rv);

    private static void SetPositionRowVersion(PlantPosition pos, byte[] rv) =>
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!.SetValue(pos, rv);

    // =========================================================================
    // Plant-Position-Configuration.md Parity Gaps (UT-PLP-008 .. UT-PLP-036)
    // =========================================================================

    // UT-PLP-008 gap: Generate expand (n=4 over m=2) InplaceUpdate/Create + BoundingBox + PlantPosition overload parity
    [Test]
    public void LayoutCalculator_GenerateExpandWithBoundingBox_ShouldPreserveExistingIdsAndMatchEntityOverload()
    {
        var rowId = Guid.NewGuid();
        var zonePolygon = CreateZonePolygon(-1, -1, 10, 7);
        var rowLine = CreateRowLine(0, 0, 9, 6);

        var entity1 = PlantPosition.Create(rowId, 1, _geometryFactory.CreatePoint(new Coordinate(1.0, 1.0)));
        var entity2 = PlantPosition.Create(rowId, 2, _geometryFactory.CreatePoint(new Coordinate(8.0, 5.0)));
        IReadOnlyList<PlantPosition> entityList = [entity1, entity2];
        IReadOnlyList<DetachedPlantPosition> detachedList =
        [
            new(entity1.Id, 1, entity1.Coordinates, _rowVersionA, false),
            new(entity2.Id, 2, entity2.Coordinates, _rowVersionA, false)
        ];

        var detachedResult = PlantPositionLayoutCalculator.Calculate("Generate", 4, rowLine, zonePolygon, detachedList);
        var entityResult = PlantPositionLayoutCalculator.Calculate("Generate", 4, rowLine, zonePolygon, entityList);

        Assert.That(detachedResult.IsSuccess, Is.True);
        Assert.That(entityResult.IsSuccess, Is.True);
        var calc = detachedResult.Value;
        var entityCalc = entityResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(calc.Positions, Has.Count.EqualTo(4));
            Assert.That(calc.SurplusPositionIds, Is.Empty);
            Assert.That(calc.Positions[0].ExpectedAction, Is.EqualTo("InplaceUpdate"));
            Assert.That(calc.Positions[0].ExistingPositionId, Is.EqualTo(entity1.Id));
            Assert.That(calc.Positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(calc.Positions[1].ExpectedAction, Is.EqualTo("InplaceUpdate"));
            Assert.That(calc.Positions[1].ExistingPositionId, Is.EqualTo(entity2.Id));
            Assert.That(calc.Positions[1].PositionCode, Is.EqualTo(2));
            Assert.That(calc.Positions[2].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(calc.Positions[2].ExistingPositionId, Is.Null);
            Assert.That(calc.Positions[2].PositionCode, Is.EqualTo(3));
            Assert.That(calc.Positions[3].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(calc.Positions[3].ExistingPositionId, Is.Null);
            Assert.That(calc.Positions[3].PositionCode, Is.EqualTo(4));
            Assert.That(calc.BoundingBox.MinLongitude, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(calc.BoundingBox.MinLatitude, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(calc.BoundingBox.MaxLongitude, Is.EqualTo(9.0).Within(1e-9));
            Assert.That(calc.BoundingBox.MaxLatitude, Is.EqualTo(6.0).Within(1e-9));

            Assert.That(entityCalc.Positions, Has.Count.EqualTo(4));
            for (var i = 0; i < 4; i++)
            {
                Assert.That(entityCalc.Positions[i].PositionCode, Is.EqualTo(calc.Positions[i].PositionCode));
                Assert.That(entityCalc.Positions[i].ExpectedAction, Is.EqualTo(calc.Positions[i].ExpectedAction));
                Assert.That(entityCalc.Positions[i].ExistingPositionId, Is.EqualTo(calc.Positions[i].ExistingPositionId));
                Assert.That(entityCalc.Positions[i].Coordinates.X, Is.EqualTo(calc.Positions[i].Coordinates.X).Within(1e-12));
                Assert.That(entityCalc.Positions[i].Coordinates.Y, Is.EqualTo(calc.Positions[i].Coordinates.Y).Within(1e-12));
            }
        });
    }

    // UT-PLP-009 gap: Append k=3 places sequentially at mLast + j * deltaL / k
    [Test]
    public void LayoutCalculator_AppendMultiplePositions_ShouldSpaceEquidistantlyWithSequentialCodes()
    {
        var zonePolygon = CreateZonePolygon(-1, -1, 11, 11);
        var rowLine = CreateRowLine(0, 0, 10, 0);
        IReadOnlyList<DetachedPlantPosition> existing =
        [
            new(Guid.NewGuid(), 1, _geometryFactory.CreatePoint(new Coordinate(0, 0)), _rowVersionA, true),
            new(Guid.NewGuid(), 4, _geometryFactory.CreatePoint(new Coordinate(4, 0)), _rowVersionA, false)
        ];

        var result = PlantPositionLayoutCalculator.Calculate("Append", 3, rowLine, zonePolygon, existing);

        Assert.That(result.IsSuccess, Is.True);
        var positions = result.Value.Positions;

        Assert.Multiple(() =>
        {
            Assert.That(positions, Has.Count.EqualTo(5));
            Assert.That(positions[0].ExpectedAction, Is.EqualTo("Unchanged"));
            Assert.That(positions[0].PositionCode, Is.EqualTo(1));
            Assert.That(positions[1].ExpectedAction, Is.EqualTo("Unchanged"));
            Assert.That(positions[1].PositionCode, Is.EqualTo(4));

            Assert.That(positions[2].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(positions[2].PositionCode, Is.EqualTo(5));
            Assert.That(positions[2].ExistingPositionId, Is.Null);
            Assert.That(positions[2].Coordinates.X, Is.EqualTo(6.0).Within(1e-9));
            Assert.That(positions[2].MeasureAlongRow, Is.EqualTo(6.0).Within(1e-9));

            Assert.That(positions[3].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(positions[3].PositionCode, Is.EqualTo(6));
            Assert.That(positions[3].Coordinates.X, Is.EqualTo(8.0).Within(1e-9));
            Assert.That(positions[3].MeasureAlongRow, Is.EqualTo(8.0).Within(1e-9));

            Assert.That(positions[4].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(positions[4].PositionCode, Is.EqualTo(7));
            Assert.That(positions[4].Coordinates.X, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(positions[4].MeasureAlongRow, Is.EqualTo(10.0).Within(1e-9));
        });
    }

    // UT-PLP-010 gap: degenerate 0-length in Generate, sub-epsilon s1 <= mLast in Append, and zero coordinate advance in Append
    [Test]
    public void LayoutCalculator_RowLengthExhaustedVariants_ShouldReturnRowLengthExhausted()
    {
        var broadZone = CreateZonePolygon(-1, -1, 110, 20);
        IReadOnlyList<DetachedPlantPosition> empty = [];

        var zeroLengthRow = CreateRowLine(105.2, 10.2, 105.2, 10.2);
        var zeroLengthZone = CreateZonePolygon(105.0, 10.0, 106.0, 11.0);
        var degenerateResult = PlantPositionLayoutCalculator.Calculate("Generate", 1, zeroLengthRow, zeroLengthZone, empty);

        var subEpsilonRow = CreateRowLine(0.0, 0.0, 1.0, 0.0);
        IReadOnlyList<DetachedPlantPosition> subEpsilonExisting =
        [
            new(Guid.NewGuid(), 1, _geometryFactory.CreatePoint(new Coordinate(1.0 - 1e-15, 0.0)), _rowVersionA, false)
        ];
        var subEpsilonResult = PlantPositionLayoutCalculator.Calculate("Append", 500, subEpsilonRow, broadZone, subEpsilonExisting);

        var zeroAdvanceRow = CreateRowLine(100.0, 10.0, 100.0 + 1e-13, 10.0);
        IReadOnlyList<DetachedPlantPosition> zeroAdvanceExisting =
        [
            new(Guid.NewGuid(), 1, _geometryFactory.CreatePoint(new Coordinate(100.0, 10.0)), _rowVersionA, false)
        ];
        var zeroAdvanceResult = PlantPositionLayoutCalculator.Calculate("Append", 500, zeroAdvanceRow, broadZone, zeroAdvanceExisting);

        Assert.Multiple(() =>
        {
            Assert.That(degenerateResult.IsFailure, Is.True);
            Assert.That(degenerateResult.Error, Is.EqualTo(PlantPositionErrors.RowLengthExhausted));
            Assert.That(subEpsilonResult.IsFailure, Is.True);
            Assert.That(subEpsilonResult.Error, Is.EqualTo(PlantPositionErrors.RowLengthExhausted));
            Assert.That(zeroAdvanceResult.IsFailure, Is.True);
            Assert.That(zeroAdvanceResult.Error, Is.EqualTo(PlantPositionErrors.RowLengthExhausted));
        });
    }

    // UT-PLP-011 gap: Append empty row, unsupported mode 'Other', and candidate in interior hole
    [Test]
    public void LayoutCalculator_NegativeBranchesAndZoneHole_ShouldReturnExpectedFailures()
    {
        var zoneWithHole = CreateZoneWithHolePolygon();
        var normalRow = CreateRowLine(105.71, 10.01, 105.79, 10.01);
        IReadOnlyList<DetachedPlantPosition> empty = [];

        var appendEmptyResult = PlantPositionLayoutCalculator.Calculate("Append", 1, normalRow, zoneWithHole, empty);
        var invalidModeResult = PlantPositionLayoutCalculator.Calculate("Other", 1, normalRow, zoneWithHole, empty);

        var rowCrossingHole = CreateRowLine(105.715, 10.03, 105.745, 10.03);
        var generateHoleResult = PlantPositionLayoutCalculator.Calculate("Generate", 3, rowCrossingHole, zoneWithHole, empty);

        var rowEndingInHole = CreateRowLine(105.715, 10.03, 105.73, 10.03);
        IReadOnlyList<DetachedPlantPosition> validAnchor =
        [
            new(Guid.NewGuid(), 1, _geometryFactory.CreatePoint(new Coordinate(105.715, 10.03)), _rowVersionA, false)
        ];
        var appendHoleResult = PlantPositionLayoutCalculator.Calculate("Append", 1, rowEndingInHole, zoneWithHole, validAnchor);

        Assert.Multiple(() =>
        {
            Assert.That(appendEmptyResult.IsFailure, Is.True);
            Assert.That(appendEmptyResult.Error.Code, Is.EqualTo(PlantPositionValidationCodes.AppendRequiresExistingPositions));
            Assert.That(invalidModeResult.IsFailure, Is.True);
            Assert.That(invalidModeResult.Error.Code, Is.EqualTo(PlantPositionValidationCodes.ModeInvalid));
            Assert.That(generateHoleResult.IsFailure, Is.True);
            Assert.That(generateHoleResult.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
            Assert.That(appendHoleResult.IsFailure, Is.True);
            Assert.That(appendHoleResult.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
        });
    }

    // UT-PLP-012: PositionCode == int.MaxValue overflow in both Generate and Append (across both overloads)
    [Test]
    public void LayoutCalculator_WhenExistingPositionCodeIsIntMaxValue_ShouldReturnPositionCodeOverflow()
    {
        var rowId = Guid.NewGuid();
        var zonePolygon = CreateZonePolygon(-1, -1, 11, 11);
        var rowLine = CreateRowLine(0, 0, 10, 0);
        var anchorPoint = _geometryFactory.CreatePoint(new Coordinate(2, 0));

        IReadOnlyList<DetachedPlantPosition> detachedExisting =
        [
            new(Guid.NewGuid(), int.MaxValue, anchorPoint, _rowVersionA, false)
        ];
        IReadOnlyList<PlantPosition> entityExisting =
        [
            PlantPosition.Create(rowId, int.MaxValue, anchorPoint)
        ];

        var generateOverflow = PlantPositionLayoutCalculator.Calculate("Generate", 2, rowLine, zonePolygon, detachedExisting);
        var appendOverflow = PlantPositionLayoutCalculator.Calculate("Append", 1, rowLine, zonePolygon, detachedExisting);
        var entityGenerateOverflow = PlantPositionLayoutCalculator.Calculate("Generate", 2, rowLine, zonePolygon, entityExisting);
        var entityAppendOverflow = PlantPositionLayoutCalculator.Calculate("Append", 1, rowLine, zonePolygon, entityExisting);

        Assert.Multiple(() =>
        {
            Assert.That(generateOverflow.IsFailure, Is.True);
            Assert.That(generateOverflow.Error.Code, Is.EqualTo(PlantPositionValidationCodes.PositionCodeOverflow));
            Assert.That(appendOverflow.IsFailure, Is.True);
            Assert.That(appendOverflow.Error.Code, Is.EqualTo(PlantPositionValidationCodes.PositionCodeOverflow));
            Assert.That(entityGenerateOverflow.IsFailure, Is.True);
            Assert.That(entityGenerateOverflow.Error.Code, Is.EqualTo(PlantPositionValidationCodes.PositionCodeOverflow));
            Assert.That(entityAppendOverflow.IsFailure, Is.True);
            Assert.That(entityAppendOverflow.Error.Code, Is.EqualTo(PlantPositionValidationCodes.PositionCodeOverflow));
        });
    }

    // UT-PLP-014 gap: mode case-sensitivity ('generate' vs 'Generate'), entity overload parity, and untested param changes
    [Test]
    public void SnapshotTokenGenerator_ModeCasingEntityOverloadAndScopeVariations_ShouldBehaveCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var rowLine = CreateRowLine(105.2, 10.2, 105.8, 10.8);
        var existingId = Guid.NewGuid();

        var existingEntity = PlantPosition.Create(rowId, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        SetId(existingEntity, existingId);
        SetPositionRowVersion(existingEntity, _rowVersionA);

        IReadOnlyList<ExistingPositionSnapshotItem> existingItems =
        [
            new(existingId, 1, 105.2, 10.2, Convert.ToBase64String(_rowVersionA))
        ];
        IReadOnlyList<PlantPosition> existingEntities = [existingEntity];

        IReadOnlyList<CalculatedCandidatePosition> calcCandidates =
        [
            new(1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)), 0.0, "InplaceUpdate", existingId),
            new(2, _geometryFactory.CreatePoint(new Coordinate(105.8, 10.8)), 0.8485, "Create", null)
        ];
        IReadOnlyList<CandidatePositionSnapshotItem> snapshotCandidates =
        [
            new(1, 105.2, 10.2, "InplaceUpdate", existingId),
            new(2, 105.8, 10.8, "Create", null)
        ];
        Guid[] emptySurplus = [];
        Guid[] nonEmptySurplus = [Guid.NewGuid()];

        var dtoToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, emptySurplus);
        var entityToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingEntities, calcCandidates, emptySurplus);

        var lowercaseModeToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, emptySurplus);
        var diffOrchardToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            Guid.NewGuid(), zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, emptySurplus);
        var diffZoneToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, Guid.NewGuid(), rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, emptySurplus);
        var diffRowToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, Guid.NewGuid(), "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, emptySurplus);
        var diffExistingToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            [], snapshotCandidates, emptySurplus);
        var diffCandidateToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, [], emptySurplus);
        var diffSurplusToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchardId, zoneId, rowId, "Generate", 2, rowLine, _rowVersionA, _rowVersionB,
            existingItems, snapshotCandidates, nonEmptySurplus);

        Assert.Multiple(() =>
        {
            Assert.That(PlantPositionSnapshotTokenGenerator.AlgorithmVersion, Is.EqualTo("1.0"));
            Assert.That(dtoToken, Has.Length.EqualTo(43));
            Assert.That(entityToken, Is.EqualTo(dtoToken));
            Assert.That(lowercaseModeToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffOrchardToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffZoneToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffRowToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffExistingToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffCandidateToken, Is.Not.EqualTo(dtoToken));
            Assert.That(diffSurplusToken, Is.Not.EqualTo(dtoToken));
        });
    }

    // UT-PLP-015 gap: 42 chars, 44 chars, 43 chars with '=', and 43 chars with '-' & '_'
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", false)]
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", false)]
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=", false)]
    [TestCase("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdef012345678-_", true)]
    public void SnapshotTokenGenerator_IsValidToken_BoundaryFormats_ShouldValidateCorrectly(string token, bool expected)
    {
        Assert.That(PlantPositionSnapshotTokenGenerator.IsValidToken(token), Is.EqualTo(expected));
    }

    // UT-PLP-017 gap: lowercase 'generate'/'append' in validator + BoundingBox/ExpectedAction/flags in Preview
    [Test]
    public async Task PreviewPlantPositions_LowercaseModesAndInitialResponseContract_ShouldSucceedWithFlags()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var genValResult = validator.TestValidate(new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "generate", 3));
        var appValResult = validator.TestValidate(new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "append", 2));

        var snapshot = new RowPreviewSnapshot(
            Guid.NewGuid(),
            true,
            Guid.NewGuid(),
            CreateZonePolygon(),
            _rowVersionA,
            Guid.NewGuid(),
            CreateRowLine(),
            _rowVersionB,
            [],
            false,
            false);

        var queries = new FakePlantPositionQueries
        {
            PreviewSnapshotResult = Result.Success(snapshot)
        };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var result = await handler.Handle(
            new PreviewPlantPositionsQuery(snapshot.OrchardId, snapshot.ZoneId, snapshot.RowId, "generate", 3),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            genValResult.ShouldNotHaveAnyValidationErrors();
            appValResult.ShouldNotHaveAnyValidationErrors();
            Assert.That(result.IsSuccess, Is.True);
            var preview = result.Value;
            Assert.That(preview.Mode, Is.EqualTo("generate"));
            Assert.That(preview.Count, Is.EqualTo(3));
            Assert.That(preview.LayoutSnapshotToken, Has.Length.EqualTo(43));
            Assert.That(preview.Positions, Has.Count.EqualTo(3));
            Assert.That(preview.Positions.All(p => string.Equals(p.ExpectedAction, "Create", StringComparison.Ordinal)), Is.True);
            Assert.That(preview.Positions.All(p => p.ExistingPositionId is null), Is.True);
            Assert.That(preview.SurplusCount, Is.EqualTo(0));
            Assert.That(preview.SurplusPositionIds, Is.Empty);
            Assert.That(preview.CannotReduceDueToHistory, Is.False);
            Assert.That(preview.CannotRegenerateDueToPlants, Is.False);
            Assert.That(preview.BoundingBox, Is.Not.Null);
            Assert.That(preview.BoundingBox!.MinLongitude, Is.EqualTo(105.2).Within(1e-9));
            Assert.That(preview.BoundingBox.MaxLongitude, Is.EqualTo(105.8).Within(1e-9));
            Assert.That(preview.BoundingBox.MinLatitude, Is.EqualTo(10.2).Within(1e-9));
            Assert.That(preview.BoundingBox.MaxLatitude, Is.EqualTo(10.8).Within(1e-9));
        });
    }

    // UT-PLP-018 gap: Count=1 and Count=500 pass; Zone > 500 vertices, Generate existing > 2000, Append 1999 + 2 vs 1999 + 1
    [Test]
    public async Task PreviewPlantPositions_BoundaryCountsAndBudgetCeilings_ShouldEnforceExactLimits()
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        validator.TestValidate(new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 1))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 500))
            .ShouldNotHaveAnyValidationErrors();

        var ringCoords = new List<Coordinate>(501);
        for (var i = 0; i < 500; i++)
        {
            var angle = 2.0 * Math.PI * i / 500.0;
            ringCoords.Add(new Coordinate(105.5 + (0.4 * Math.Cos(angle)), 10.5 + (0.4 * Math.Sin(angle))));
        }
        ringCoords.Add(ringCoords[0]);
        var complexZone = _geometryFactory.CreatePolygon([.. ringCoords]);

        var zoneOverSnapshot = new RowPreviewSnapshot(
            Guid.NewGuid(), true, Guid.NewGuid(), complexZone, _rowVersionA,
            Guid.NewGuid(), CreateRowLine(), _rowVersionB, [], false, false);
        var queries = new FakePlantPositionQueries { PreviewSnapshotResult = Result.Success(zoneOverSnapshot) };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));
        var zoneOverResult = await handler.Handle(
            new PreviewPlantPositionsQuery(zoneOverSnapshot.OrchardId, zoneOverSnapshot.ZoneId, zoneOverSnapshot.RowId, "Generate", 3),
            CancellationToken.None);

        var validZone = CreateZonePolygon();
        var validRow = CreateRowLine();
        var existing2001 = Enumerable.Range(1, 2001)
            .Select(i => new DetachedPlantPosition(
                Guid.NewGuid(),
                i,
                _geometryFactory.CreatePoint(new Coordinate(105.2 + (i * 0.0001), 10.2 + (i * 0.0001))),
                _rowVersionA,
                false))
            .ToList();
        var genOverSnapshot = new RowPreviewSnapshot(
            Guid.NewGuid(), true, Guid.NewGuid(), validZone, _rowVersionA,
            Guid.NewGuid(), validRow, _rowVersionB, existing2001, false, false);
        queries.PreviewSnapshotResult = Result.Success(genOverSnapshot);
        var genOverResult = await handler.Handle(
            new PreviewPlantPositionsQuery(genOverSnapshot.OrchardId, genOverSnapshot.ZoneId, genOverSnapshot.RowId, "Generate", 500),
            CancellationToken.None);

        var existing1999 = Enumerable.Range(1, 1999)
            .Select(i => new DetachedPlantPosition(
                Guid.NewGuid(),
                i,
                _geometryFactory.CreatePoint(new Coordinate(105.2 + (i * 0.0002), 10.2 + (i * 0.0002))),
                _rowVersionA,
                false))
            .ToList();
        var appendBudgetSnapshot = new RowPreviewSnapshot(
            Guid.NewGuid(), true, Guid.NewGuid(), validZone, _rowVersionA,
            Guid.NewGuid(), validRow, _rowVersionB, existing1999, false, false);
        queries.PreviewSnapshotResult = Result.Success(appendBudgetSnapshot);

        var appendOverResult = await handler.Handle(
            new PreviewPlantPositionsQuery(appendBudgetSnapshot.OrchardId, appendBudgetSnapshot.ZoneId, appendBudgetSnapshot.RowId, "Append", 2),
            CancellationToken.None);
        var appendExactResult = await handler.Handle(
            new PreviewPlantPositionsQuery(appendBudgetSnapshot.OrchardId, appendBudgetSnapshot.ZoneId, appendBudgetSnapshot.RowId, "Append", 1),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(complexZone.NumPoints, Is.EqualTo(501));
            Assert.That(zoneOverResult.IsFailure, Is.True);
            Assert.That(zoneOverResult.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
            Assert.That(genOverResult.IsFailure, Is.True);
            Assert.That(genOverResult.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
            Assert.That(appendOverResult.IsFailure, Is.True);
            Assert.That(appendOverResult.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
            Assert.That(appendExactResult.IsSuccess, Is.True);
            Assert.That(appendExactResult.Value.Positions, Has.Count.EqualTo(2000));
        });
    }

    // UT-PLP-019 gap: whitespace Mode = "   " / "" / null emits duplicate PlantPosition.Mode.Invalid entries
    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void PreviewPlantPositionsValidator_WhenModeBlankOrNull_ShouldEmitDuplicateModeInvalidErrors(string? blankMode)
    {
        var validator = new PreviewPlantPositionsQueryValidator();
        var result = validator.TestValidate(
            new PreviewPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), blankMode!, 5));

        var modeCodes = result.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(PreviewPlantPositionsQuery.Mode), StringComparison.Ordinal))
            .Select(e => e.ErrorCode)
            .ToArray();

        Assert.That(modeCodes, Is.EqualTo(_generateModeDuplicateErrorCodes));
    }

    // UT-PLP-020 gap: Append on empty row + Zone.NotFound / PlantingRow.NotFound propagation
    [Test]
    public async Task PreviewPlantPositionsHandler_AppendEmptyRowAndHierarchyNotFound_ShouldFailAppropriately()
    {
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var emptySnapshot = new RowPreviewSnapshot(
            Guid.NewGuid(), true, zoneId, CreateZonePolygon(), _rowVersionA,
            rowId, CreateRowLine(), _rowVersionB, [], false, false);

        var queries = new FakePlantPositionQueries { PreviewSnapshotResult = Result.Success(emptySnapshot) };
        var handler = new PreviewPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var appendEmptyResult = await handler.Handle(
            new PreviewPlantPositionsQuery(emptySnapshot.OrchardId, zoneId, rowId, "Append", 2),
            CancellationToken.None);

        queries.PreviewSnapshotResult = Result.Failure<RowPreviewSnapshot>(ZoneErrors.NotFound(zoneId));
        var zoneNotFoundResult = await handler.Handle(
            new PreviewPlantPositionsQuery(emptySnapshot.OrchardId, zoneId, rowId, "Generate", 2),
            CancellationToken.None);

        queries.PreviewSnapshotResult = Result.Failure<RowPreviewSnapshot>(PlantingRowErrors.NotFound(rowId));
        var rowNotFoundResult = await handler.Handle(
            new PreviewPlantPositionsQuery(emptySnapshot.OrchardId, zoneId, rowId, "Generate", 2),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(appendEmptyResult.IsFailure, Is.True);
            Assert.That(appendEmptyResult.Error, Is.EqualTo(PlantPositionErrors.AppendRequiresExistingPositions));
            Assert.That(zoneNotFoundResult.IsFailure, Is.True);
            Assert.That(zoneNotFoundResult.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(rowNotFoundResult.IsFailure, Is.True);
            Assert.That(rowNotFoundResult.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
        });
    }

    // UT-PLP-023 gap: exact ChangeHistory ChangedFields/OldValues/NewValues JSON, ActorType, ChangedBy, Reason == null across Generate & Append
    [Test]
    public async Task ConfigurePlantPositionsHandler_CreateUpdateAndAppend_ShouldRecordExactAuditJson()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        SetZoneRowVersion(zone, _rowVersionA);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        SetRowRowVersion(row, _rowVersionB);

        var existing1 = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.1, 10.1)));
        var existing2 = PlantPosition.Create(row.Id, 2, _geometryFactory.CreatePoint(new Coordinate(105.9, 10.9)));
        SetPositionRowVersion(existing1, _rowVersionA);
        SetPositionRowVersion(existing2, _rowVersionB);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([existing1, existing2]);
        var plantRepo = new FakePlantRepository();
        plantRepo.PositionIdsWithPlants.Add(existing1.Id);
        var historyRepo = new FakeChangeHistoryRepository();
        var timeProvider = new FakeTimeProvider(_fixedUtcNow);

        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, plantRepo, historyRepo, new FakeCurrentUser(ownerId), timeProvider);

        var calc = PlantPositionLayoutCalculator.Calculate("Generate", 4, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "Generate", 4, row.RowLineGeometry, zone.RowVersion, row.RowVersion,
            posRepo.Positions, calc.Positions, calc.SurplusPositionIds);

        var expandResult = await handler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 4, token),
            CancellationToken.None);

        Assert.That(expandResult.IsSuccess, Is.True);
        var updateHistory = historyRepo.Histories.First(h => string.Equals(h.Action, "Update", StringComparison.Ordinal) && h.EntityId == existing1.Id);
        var createHistory = historyRepo.Histories.First(h => string.Equals(h.Action, "Create", StringComparison.Ordinal));
        var createdPos = posRepo.Positions.First(p => p.Id == createHistory.EntityId);

        using var updateOldDoc = JsonDocument.Parse(updateHistory.OldValues!);
        using var updateNewDoc = JsonDocument.Parse(updateHistory.NewValues!);
        using var createNewDoc = JsonDocument.Parse(createHistory.NewValues!);

        // Also execute Append from empty-after-endpoint scenario on a fresh row (codes 1 -> 2,3)
        var appendRow = PlantingRow.Create(zone.Id, "ROW-02", "Row 2", CreateRowLine());
        SetRowRowVersion(appendRow, _rowVersionA);
        rowRepo.PlantingRows.Add(appendRow);
        var anchorPos = PlantPosition.Create(appendRow.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        SetPositionRowVersion(anchorPos, _rowVersionA);
        posRepo.Positions.Add(anchorPos);
        plantRepo.PositionIdsWithPlants.Add(anchorPos.Id);

        var appendHistBefore = historyRepo.Histories.Count;
        var appendRowPositions = await posRepo.GetByRowIdAsync(appendRow.Id, CancellationToken.None);
        var appendCalc = PlantPositionLayoutCalculator.Calculate("Append", 2, appendRow.RowLineGeometry, zone.ZonePolygon, appendRowPositions).Value;
        var appendToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, appendRow.Id, "Append", 2, appendRow.RowLineGeometry, zone.RowVersion, appendRow.RowVersion,
            appendRowPositions, appendCalc.Positions, appendCalc.SurplusPositionIds);
        var appendResult = await handler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, appendRow.Id, "Append", 2, appendToken),
            CancellationToken.None);

        Assert.That(appendResult.IsSuccess, Is.True);
        var appendCreateHistories = historyRepo.Histories.Skip(appendHistBefore).ToList();
        using var appendCreateDoc = JsonDocument.Parse(appendCreateHistories[0].NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(expandResult.Value.Positions[0].HasPlant, Is.True);
            Assert.That(expandResult.Value.Positions[0].ActionTaken, Is.EqualTo("Updated"));

            Assert.That(updateHistory.EntityType, Is.EqualTo("PlantPosition"));
            Assert.That(updateHistory.ChangedFields, Is.EqualTo("Coordinates"));
            Assert.That(updateHistory.Reason, Is.Null);
            Assert.That(updateHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(updateHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(updateHistory.ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(updateOldDoc.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(105.1).Within(1e-9));
            Assert.That(updateOldDoc.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(10.1).Within(1e-9));
            Assert.That(updateNewDoc.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(105.2).Within(1e-9));
            Assert.That(updateNewDoc.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(10.2).Within(1e-9));

            Assert.That(createHistory.EntityType, Is.EqualTo("PlantPosition"));
            Assert.That(createHistory.ChangedFields, Is.EqualTo("PositionCode,Coordinates"));
            Assert.That(createHistory.OldValues, Is.Null);
            Assert.That(createHistory.Reason, Is.Null);
            Assert.That(createHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(createHistory.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(createHistory.ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(createNewDoc.RootElement.GetProperty("PositionCode").GetInt32(), Is.EqualTo(createdPos.PositionCode));
            Assert.That(createNewDoc.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(createdPos.Coordinates.X).Within(1e-9));
            Assert.That(createNewDoc.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(createdPos.Coordinates.Y).Within(1e-9));

            Assert.That(appendResult.Value.Positions[0].ActionTaken, Is.EqualTo("Unchanged"));
            Assert.That(appendResult.Value.Positions[0].HasPlant, Is.True);
            Assert.That(appendResult.Value.Positions[1].ActionTaken, Is.EqualTo("Created"));
            Assert.That(appendResult.Value.Positions[1].PositionCode, Is.EqualTo(2));
            Assert.That(appendResult.Value.Positions[2].PositionCode, Is.EqualTo(3));
            Assert.That(appendCreateHistories, Has.Count.EqualTo(2));
            Assert.That(appendCreateHistories[0].Action, Is.EqualTo("Create"));
            Assert.That(appendCreateHistories[0].ChangedFields, Is.EqualTo("PositionCode,Coordinates"));
            Assert.That(appendCreateHistories[0].OldValues, Is.Null);
            Assert.That(appendCreateHistories[0].Reason, Is.Null);
            Assert.That(appendCreateHistories[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(appendCreateHistories[0].ChangedBy, Is.EqualTo(ownerId));
            Assert.That(appendCreateDoc.RootElement.GetProperty("PositionCode").GetInt32(), Is.EqualTo(2));
        });
    }

    // UT-PLP-024 gap: lowercase 'generate' exact no-op returns literal 'Generate' + delegate RowVersion JSON serialization
    [Test]
    public async Task ConfigurePlantPositions_LowercaseGenerateNoOpAndDelegateSerialization_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        SetZoneRowVersion(zone, _rowVersionA);
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        SetRowRowVersion(row, _rowVersionB);

        var p1 = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        var p2 = PlantPosition.Create(row.Id, 2, _geometryFactory.CreatePoint(new Coordinate(105.8, 10.8)));
        SetPositionRowVersion(p1, _rowVersionA);
        SetPositionRowVersion(p2, _rowVersionB);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.AddRange([p1, p2]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo, new FakeCurrentUser(ownerId), TimeProvider.System);

        var calc = PlantPositionLayoutCalculator.Calculate("generate", 2, row.RowLineGeometry, zone.ZonePolygon, posRepo.Positions).Value;
        var token = PlantPositionSnapshotTokenGenerator.GenerateToken(
            orchard.Id, zone.Id, row.Id, "generate", 2, row.RowLineGeometry, zone.RowVersion, row.RowVersion,
            posRepo.Positions, calc.Positions, calc.SurplusPositionIds);

        var noOpResult = await handler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "generate", 2, token),
            CancellationToken.None);

        const string dynamicRowVersion = "cm93LWRlbGVnYXRl";
        var itemDto = new PlantPositionTotalStateDto(
            p1.Id, 1, new PositionCoordinatesDto(105.2, 10.2), () => dynamicRowVersion, false, "Created");
        var responseDto = new ConfigurePlantPositionsResponse(
            row.Id, "Generate", 1, () => "cm93LXJvdw==", [itemDto]);

        var json = JsonSerializer.Serialize(responseDto);
        using var jsonDoc = JsonDocument.Parse(json);

        Assert.Multiple(() =>
        {
            Assert.That(noOpResult.IsSuccess, Is.True);
            Assert.That(noOpResult.Value.Mode, Is.EqualTo("Generate"));
            Assert.That(noOpResult.Value.Positions.All(p => string.Equals(p.ActionTaken, "Unchanged", StringComparison.Ordinal)), Is.True);
            Assert.That(historyRepo.Histories, Is.Empty);

            Assert.That(jsonDoc.RootElement.GetProperty("RowVersion").GetString(), Is.EqualTo("cm93LXJvdw=="));
            var firstItem = jsonDoc.RootElement.GetProperty("Positions")[0];
            Assert.That(firstItem.GetProperty("RowVersion").GetString(), Is.EqualTo(dynamicRowVersion));
            Assert.That(firstItem.GetProperty("ActionTaken").GetString(), Is.EqualTo("Created"));
        });
    }

    // UT-PLP-025 gap: Count 0/-1/1/500/501, token 42/44 chars + null/''/'   ' double-rule, capacity > 2000 in handler
    [Test]
    public async Task ConfigurePlantPositions_CountTokenAndCapacityBoundaries_ShouldEnforceExactLimits()
    {
        var validator = new ConfigurePlantPositionsCommandValidator();
        var validToken = new string('A', 43);

        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 1, validToken))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 500, validToken))
            .ShouldNotHaveAnyValidationErrors();

        foreach (var badCount in _nonPositiveCounts)
        {
            validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", badCount, validToken))
                .ShouldHaveValidationErrorFor(x => x.Count)
                .WithErrorCode(PlantPositionValidationCodes.CountPositiveRequired);
        }

        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 501, validToken))
            .ShouldHaveValidationErrorFor(x => x.Count)
            .WithErrorCode(PlantPositionValidationCodes.CountOutOfRange);

        string[] badLengthTokens = [new string('A', 42), new string('A', 44)];
        foreach (var badLenToken in badLengthTokens)
        {
            validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 3, badLenToken))
                .ShouldHaveValidationErrorFor(x => x.LayoutSnapshotToken)
                .WithErrorCode(PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat);
        }

        foreach (var blankToken in _blankNullableStrings)
        {
            var tokenRes = validator.TestValidate(
                new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Generate", 3, blankToken!));
            var tokenCodes = tokenRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(ConfigurePlantPositionsCommand.LayoutSnapshotToken), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(tokenCodes, Is.EqualTo(_snapshotTokenMissingErrorCodes));
        }

        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        for (var i = 1; i <= 2001; i++)
        {
            posRepo.Positions.Add(PlantPosition.Create(row.Id, i, _geometryFactory.CreatePoint(new Coordinate(105.5, 10.5))));
        }

        var handler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), new FakeChangeHistoryRepository(),
            new FakeCurrentUser(ownerId), TimeProvider.System);

        var genOverResult = await handler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 500, validToken),
            CancellationToken.None);

        posRepo.Positions.RemoveRange(1999, 2);
        var appendOverResult = await handler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Append", 2, validToken),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(genOverResult.IsFailure, Is.True);
            Assert.That(genOverResult.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
            Assert.That(appendOverResult.IsFailure, Is.True);
            Assert.That(appendOverResult.Error, Is.EqualTo(PlantPositionErrors.ResourceBudgetExceeded));
        });
    }

    // UT-PLP-026: ConfigurePlantPositionsCommandValidator empty route IDs and invalid modes
    [Test]
    public void ConfigurePlantPositionsValidator_EmptyIdsAndInvalidModes_ShouldEmitExpectedErrors()
    {
        var validator = new ConfigurePlantPositionsCommandValidator();
        var validToken = new string('A', 43);

        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), "Generate", 3, validToken))
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);

        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), "Generate", 3, validToken))
            .ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);

        validator.TestValidate(new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, "Generate", 3, validToken))
            .ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);

        foreach (var blankMode in _blankNullableStrings)
        {
            var modeRes = validator.TestValidate(
                new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), blankMode!, 3, validToken));
            var codes = modeRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(ConfigurePlantPositionsCommand.Mode), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(codes, Is.EqualTo(_generateModeDuplicateErrorCodes));
        }

        var unknownModeRes = validator.TestValidate(
            new ConfigurePlantPositionsCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "UnknownMode", 3, validToken));
        var unknownCodes = unknownModeRes.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(ConfigurePlantPositionsCommand.Mode), StringComparison.Ordinal))
            .Select(e => e.ErrorCode)
            .ToArray();
        string[] expectedUnknown = [PlantPositionValidationCodes.ModeInvalid];
        Assert.That(unknownCodes, Is.EqualTo(expectedUnknown));
    }

    // UT-PLP-027 gap: foreign orchard, Zone.NotFound, PlantingRow.NotFound, and empty-row Append (before token check)
    [Test]
    public async Task ConfigurePlantPositionsHandler_TierFailuresAndEmptyAppend_ShouldFailWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        var validToken = new string('A', 43);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var foreignHandler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo,
            new FakeCurrentUser(Guid.NewGuid()), TimeProvider.System);
        var foreignResult = await foreignHandler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Generate", 3, validToken),
            CancellationToken.None);

        var ownerHandler = new ConfigurePlantPositionsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo,
            new FakeCurrentUser(ownerId), TimeProvider.System);

        var missingZoneId = Guid.NewGuid();
        var zoneNotFoundResult = await ownerHandler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, missingZoneId, row.Id, "Generate", 3, validToken),
            CancellationToken.None);

        var missingRowId = Guid.NewGuid();
        var rowNotFoundResult = await ownerHandler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, missingRowId, "Generate", 3, validToken),
            CancellationToken.None);

        var appendEmptyResult = await ownerHandler.Handle(
            new ConfigurePlantPositionsCommand(orchard.Id, zone.Id, row.Id, "Append", 2, validToken),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(zoneNotFoundResult.IsFailure, Is.True);
            Assert.That(zoneNotFoundResult.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(rowNotFoundResult.IsFailure, Is.True);
            Assert.That(rowNotFoundResult.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
            Assert.That(appendEmptyResult.IsFailure, Is.True);
            Assert.That(appendEmptyResult.Error, Is.EqualTo(PlantPositionErrors.AppendRequiresExistingPositions));
            Assert.That(posRepo.Positions, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLP-030 gap: SetOriginalRowVersion, exact OldValues/NewValues/Reason/ActorType/ChangedAt, and PlantPositionResponse delegate JSON
    [Test]
    public async Task CorrectPlantPositionCoordinatesHandler_AuditJsonOriginalRowVersionAndResponseJson_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        SetPositionRowVersion(position, _rowVersionA);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);
        var historyRepo = new FakeChangeHistoryRepository();
        var timeProvider = new FakeTimeProvider(_fixedUtcNow);

        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo,
            new FakeCurrentUser(ownerId), timeProvider);

        var rvBase64 = Convert.ToBase64String(_rowVersionA);
        var result = await handler.Handle(
            new CorrectPlantPositionCoordinatesCommand(
                orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinatesDto(105.35, 10.45), rvBase64),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var json = JsonSerializer.Serialize(result.Value);
        using var responseJson = JsonDocument.Parse(json);
        var history = historyRepo.Histories.Single();
        using var oldJson = JsonDocument.Parse(history.OldValues!);
        using var newJson = JsonDocument.Parse(history.NewValues!);

        Assert.Multiple(() =>
        {
            Assert.That(posRepo.OriginalRowVersions.TryGetValue(position.Id, out var storedRv), Is.True);
            Assert.That(storedRv, Is.EqualTo(_rowVersionA));
            Assert.That(history.EntityType, Is.EqualTo("PlantPosition"));
            Assert.That(history.EntityId, Is.EqualTo(position.Id));
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.ChangedFields, Is.EqualTo("Coordinates"));
            Assert.That(history.Reason, Is.Null);
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.ChangedBy, Is.EqualTo(ownerId));
            Assert.That(history.ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(oldJson.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(105.2).Within(1e-9));
            Assert.That(oldJson.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(10.2).Within(1e-9));
            Assert.That(newJson.RootElement.GetProperty("Coordinates").GetProperty("Longitude").GetDouble(), Is.EqualTo(105.35).Within(1e-9));
            Assert.That(newJson.RootElement.GetProperty("Coordinates").GetProperty("Latitude").GetDouble(), Is.EqualTo(10.45).Within(1e-9));
            Assert.That(responseJson.RootElement.GetProperty("RowVersion").GetString(), Is.EqualTo(rvBase64));
        });
    }

    // UT-PLP-031 gap: valid WGS84 bounds, Latitude -91/91, NaN/Infinity dual error, RowVersion null/''/'   ' double-rule, Zone 500 vertices pass
    [Test]
    public async Task CorrectPlantPositionCoordinates_BoundsNaNInfinityRowVersionAndZone500_ShouldMatchContract()
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var validRv = Convert.ToBase64String(_rowVersionA);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(-180.0, -90.0), validRv))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(180.0, 90.0), validRv))
            .ShouldNotHaveAnyValidationErrors();

        foreach (var badLat in _outOfRangeLatitudes)
        {
            validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(105.5, badLat), validRv))
                .ShouldHaveValidationErrorFor(x => x.Coordinates.Latitude)
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange);
        }

        foreach (var nonFinite in _nonFiniteDoubles)
        {
            var lonRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(nonFinite, 10.5), validRv));
            var lonCodes = lonRes.Errors
                .Where(e => string.Equals(e.PropertyName, "Coordinates.Longitude", StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(lonCodes, Is.EqualTo(_longitudeDualErrorCodes));

            var latRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(105.5, nonFinite), validRv));
            var latCodes = latRes.Errors
                .Where(e => string.Equals(e.PropertyName, "Coordinates.Latitude", StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(latCodes, Is.EqualTo(_latitudeDualErrorCodes));
        }

        foreach (var blankRv in _blankNullableStrings)
        {
            var rvRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinatesDto(105.5, 10.5), blankRv!));
            var rvCodes = rvRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(CorrectPlantPositionCoordinatesCommand.RowVersion), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(rvCodes, Is.EqualTo(_rowVersionMissingErrorCodes));
        }

        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        SetPositionRowVersion(position, _rowVersionA);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 500 };
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);

        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), new FakeChangeHistoryRepository(),
            new FakeCurrentUser(ownerId), TimeProvider.System);
        var exact500Result = await handler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinatesDto(105.3, 10.3), validRv),
            CancellationToken.None);

        Assert.That(exact500Result.IsSuccess, Is.True);
    }

    // UT-PLP-032: CorrectPlantPositionCoordinatesCommandValidator empty IDs and null Coordinates
    [Test]
    public void CorrectPlantPositionCoordinatesValidator_EmptyIdsAndNullCoordinates_ShouldEmitRequiredErrors()
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var validRv = Convert.ToBase64String(_rowVersionA);
        var validCoords = new PositionCoordinatesDto(105.5, 10.5);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), validCoords, validRv))
            .ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), validCoords, validRv))
            .ShouldHaveValidationErrorFor(x => x.ZoneId)
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), validCoords, validRv))
            .ShouldHaveValidationErrorFor(x => x.RowId)
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, validCoords, validRv))
            .ShouldHaveValidationErrorFor(x => x.PositionId)
            .WithErrorCode(PlantPositionValidationCodes.PositionIdRequired);

        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null!, validRv))
            .ShouldHaveValidationErrorFor(x => x.Coordinates)
            .WithErrorCode(PlantPositionValidationCodes.CoordinatesRequired);
    }

    // UT-PLP-033 gap: foreign orchard, OrchardInactive, Zone.NotFound, and PlantPosition.NotFound (missing or other row)
    [Test]
    public async Task CorrectPlantPositionCoordinatesHandler_RemainingHierarchyAndInactiveGuards_ShouldFailWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        var otherRow = PlantingRow.Create(zone.Id, "ROW-02", "Row 2", CreateRowLine());
        var otherRowPos = PlantPosition.Create(otherRow.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        var validRv = Convert.ToBase64String(_rowVersionA);
        var validCoords = new PositionCoordinatesDto(105.3, 10.3);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.AddRange([row, otherRow]);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(otherRowPos);
        var historyRepo = new FakeChangeHistoryRepository();

        var foreignHandler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo,
            new FakeCurrentUser(Guid.NewGuid()), TimeProvider.System);
        var foreignResult = await foreignHandler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, otherRowPos.Id, validCoords, validRv),
            CancellationToken.None);

        var ownerHandler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), historyRepo,
            new FakeCurrentUser(ownerId), TimeProvider.System);

        var missingZoneId = Guid.NewGuid();
        var zoneNotFound = await ownerHandler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, missingZoneId, row.Id, otherRowPos.Id, validCoords, validRv),
            CancellationToken.None);

        var missingPosId = Guid.NewGuid();
        var posMissing = await ownerHandler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, missingPosId, validCoords, validRv),
            CancellationToken.None);

        var posWrongRow = await ownerHandler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, otherRowPos.Id, validCoords, validRv),
            CancellationToken.None);

        orchard.Deactivate("Inactive orchard");
        var inactiveResult = await ownerHandler.Handle(
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, otherRowPos.Id, validCoords, validRv),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(foreignResult.IsFailure, Is.True);
            Assert.That(foreignResult.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(zoneNotFound.IsFailure, Is.True);
            Assert.That(zoneNotFound.Error.Code, Is.EqualTo(ZoneErrors.NotFoundCode));
            Assert.That(posMissing.IsFailure, Is.True);
            Assert.That(posMissing.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
            Assert.That(posWrongRow.IsFailure, Is.True);
            Assert.That(posWrongRow.Error.Code, Is.EqualTo(PlantPositionErrors.NotFoundCode));
            Assert.That(inactiveResult.IsFailure, Is.True);
            Assert.That(inactiveResult.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLP-034 gap: unparseable RowVersion bypassing validator returns ConcurrencyConflict
    [Test]
    public async Task CorrectPlantPositionCoordinatesHandler_WhenRowVersionUnparseable_ShouldReturnConcurrencyConflict()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("VO-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "ZONE-01", "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateRowLine());
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        SetPositionRowVersion(position, _rowVersionA);

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository();
        zoneRepo.Zones.Add(zone);
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var posRepo = new FakePlantPositionRepository();
        posRepo.Positions.Add(position);

        var handler = new CorrectPlantPositionCoordinatesCommandHandler(
            orchardRepo, zoneRepo, rowRepo, posRepo, new FakePlantRepository(), new FakeChangeHistoryRepository(),
            new FakeCurrentUser(ownerId), TimeProvider.System);

        var result = await handler.Handle(
            new CorrectPlantPositionCoordinatesCommand(
                orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinatesDto(105.3, 10.3), "not-valid-base64!"),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.ConcurrencyConflict));
        });
    }

    // UT-PLP-035 gap: empty RowCount == 0 and populated positions ordered ascending by PositionCode
    [Test]
    public async Task GetPlantPositionsHandler_EmptyAndOrderedRows_ShouldReturnExactListContract()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var queries = new FakePlantPositionQueries();
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        queries.PositionsListResult = Result.Success(new PlantPositionListResponse(rowId, 0, []));
        var emptyResult = await handler.Handle(new GetPlantPositionsQuery(orchardId, zoneId, rowId), CancellationToken.None);

        var orderedItems = new List<PlantPositionListItemDto>
        {
            new(Guid.NewGuid(), 1, new PositionCoordinatesDto(105.2, 10.2), false, "rv1"),
            new(Guid.NewGuid(), 2, new PositionCoordinatesDto(105.5, 10.5), true, "rv2"),
            new(Guid.NewGuid(), 3, new PositionCoordinatesDto(105.8, 10.8), false, "rv3")
        };
        queries.PositionsListResult = Result.Success(new PlantPositionListResponse(rowId, 3, orderedItems));
        var populatedResult = await handler.Handle(new GetPlantPositionsQuery(orchardId, zoneId, rowId), CancellationToken.None);

        int[] expectedCodes = [1, 2, 3];
        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsSuccess, Is.True);
            Assert.That(emptyResult.Value.RowId, Is.EqualTo(rowId));
            Assert.That(emptyResult.Value.RowCount, Is.EqualTo(0));
            Assert.That(emptyResult.Value.Positions, Is.Empty);

            Assert.That(populatedResult.IsSuccess, Is.True);
            Assert.That(populatedResult.Value.RowCount, Is.EqualTo(3));
            Assert.That(populatedResult.Value.Positions.Select(p => p.PositionCode).ToArray(), Is.EqualTo(expectedCodes));
        });
    }

    // UT-PLP-036 gap: inclusive RowCount == 2000 boundary succeeds
    [Test]
    public async Task GetPlantPositionsHandler_WhenRowCountEquals2000_ShouldReturnSuccess()
    {
        var rowId = Guid.NewGuid();
        var queries = new FakePlantPositionQueries
        {
            PositionsListResult = Result.Success(new PlantPositionListResponse(rowId, 2000, []))
        };
        var handler = new GetPlantPositionsQueryHandler(queries, new FakeCurrentUser(Guid.NewGuid()));

        var result = await handler.Handle(
            new GetPlantPositionsQuery(Guid.NewGuid(), Guid.NewGuid(), rowId),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.RowCount, Is.EqualTo(2000));
        });
    }

    // =========================================================================
    // Orchard-Map.md Parity Gaps (UT-MAP-008, 011, 012, 013, 018)
    // =========================================================================

    // UT-MAP-008: Inactive orchard allows map reads per SPEC 12.3
    [Test]
    public async Task GetOrchardMapHandler_WhenOrchardIsInactive_ShouldReturnSuccessWithLayers()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zone = new MapZoneDto(Guid.NewGuid(), "ZN-01", "Zone 1", _mapBoundaryDto, 1, 0);
        var queries = new FakeOrchardMapQueries
        {
            LayersResult = new OrchardMapLayersDto([zone], [], [], [])
        };
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderDto(orchardId, "ORC-INACT", "Dormant Orchard", OrchardStatus.Inactive, _mapBoundaryDto);

        var handler = new GetOrchardMapQueryHandler(queries, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));
        var result = await handler.Handle(new GetOrchardMapQuery(null, null, null, null, null), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.Status, Is.EqualTo(OrchardStatus.Inactive));
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Boundary, Is.EqualTo(_mapBoundaryDto));
            Assert.That(result.Value.Zones, Has.Count.EqualTo(1));
            Assert.That(queries.GetMapLayersCallCount, Is.EqualTo(1));
        });
    }

    // UT-MAP-011 gap: symmetric single-bound subsets (MinLatitude only, MaxLongitude only, MaxLatitude only)
    [Test]
    public void GetOrchardMapValidator_WhenSingleBoundProvided_ShouldRequireOtherThreeBounds()
    {
        var validator = new GetOrchardMapQueryValidator();

        var onlyMinLat = validator.TestValidate(new GetOrchardMapQuery(null, null, 10.1, null, null));
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MaxLongitude).WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired);
        onlyMinLat.ShouldHaveValidationErrorFor(x => x.MaxLatitude).WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired);
        onlyMinLat.ShouldNotHaveValidationErrorFor(x => x.MinLatitude);

        var onlyMaxLon = validator.TestValidate(new GetOrchardMapQuery(null, null, null, 106.4, null));
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MinLatitude).WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired);
        onlyMaxLon.ShouldHaveValidationErrorFor(x => x.MaxLatitude).WithErrorCode(OrchardMapValidationCodes.MaxLatitudeRequired);
        onlyMaxLon.ShouldNotHaveValidationErrorFor(x => x.MaxLongitude);

        var onlyMaxLat = validator.TestValidate(new GetOrchardMapQuery(null, null, null, null, 10.4));
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MinLongitude).WithErrorCode(OrchardMapValidationCodes.MinLongitudeRequired);
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MinLatitude).WithErrorCode(OrchardMapValidationCodes.MinLatitudeRequired);
        onlyMaxLat.ShouldHaveValidationErrorFor(x => x.MaxLongitude).WithErrorCode(OrchardMapValidationCodes.MaxLongitudeRequired);
        onlyMaxLat.ShouldNotHaveValidationErrorFor(x => x.MaxLatitude);
    }

    // UT-MAP-012 gap: symmetric out-of-range variants (MinLongitude=181, MinLatitude=91, MaxLongitude=-181, MaxLatitude=-91)
    [Test]
    public void GetOrchardMapValidator_SymmetricOutOfRangeBounds_ShouldFailWithOutOfRangeCodes()
    {
        var validator = new GetOrchardMapQueryValidator();
        var validArea = new GetOrchardMapQuery(null, 106.1, 10.1, 106.4, 10.4);

        validator.TestValidate(new GetOrchardMapQuery(null, -180.0, -90.0, 180.0, 90.0))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(validArea with { MinLongitude = 181.0 })
            .ShouldHaveValidationErrorFor(x => x.MinLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLongitudeOutOfRange);

        validator.TestValidate(validArea with { MinLatitude = 91.0 })
            .ShouldHaveValidationErrorFor(x => x.MinLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MinLatitudeOutOfRange);

        validator.TestValidate(validArea with { MaxLongitude = -181.0 })
            .ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);

        validator.TestValidate(validArea with { MaxLatitude = -91.0 })
            .ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    // UT-MAP-013 gap: MaxLongitude < MinLongitude and MaxLatitude == MinLatitude
    [Test]
    public void GetOrchardMapValidator_RemainingRelativeOrderingViolations_ShouldFail()
    {
        var validator = new GetOrchardMapQueryValidator();

        validator.TestValidate(new GetOrchardMapQuery(null, 106.1, 10.1, 106.0, 10.4))
            .ShouldHaveValidationErrorFor(x => x.MaxLongitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLongitudeOutOfRange);

        validator.TestValidate(new GetOrchardMapQuery(null, 106.1, 10.0, 106.4, 10.0))
            .ShouldHaveValidationErrorFor(x => x.MaxLatitude)
            .WithErrorCode(OrchardMapValidationCodes.MaxLatitudeOutOfRange);
    }

    // UT-MAP-018: OrchardMapDto, child DTOs, nullability, and shallow record 'with' semantics
    [Test]
    public void OrchardMapDtos_ConstructionNullabilityAndShallowWith_ShouldPreserveContract()
    {
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var posId1 = Guid.NewGuid();
        var posId2 = Guid.NewGuid();
        var plantId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var lineDto = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var pointDto = new MapGeoJsonPointDto("Point", [106.15, 10.15]);
        var plantDto = new MapPlantDto(plantId, varietyId, "Pomelo", PlantLifecycleStatus.Active, _defaultPlantingDate);
        var zoneDto = new MapZoneDto(zoneId, "ZN-01", "North", _mapBoundaryDto, 2, 1);
        var rowDto = new MapRowDto(rowId, zoneId, "RW-01", "Row 1", lineDto, 1, 0);
        var posWithPlant = new MapPositionDto(posId1, rowId, 1, pointDto, plantDto, 1, 0);
        var posWithoutPlant = new MapPositionDto(posId2, rowId, 2, pointDto, null, 0, 0);
        var layersDto = new OrchardMapLayersDto([zoneDto], [rowDto], [posWithPlant, posWithoutPlant], [OrchardMapLayer.Positions]);
        var bbox = new MapBoundingBox(106.1, 10.1, 106.4, 10.4);

        var populatedMap = new OrchardMapDto(
            orchardId, "ORCH-01", "Orchard 1", OrchardStatus.Active, true, _mapBoundaryDto,
            [zoneDto], [rowDto], [posWithPlant, posWithoutPlant], [OrchardMapLayer.Positions]);
        var emptyMap = new OrchardMapDto(
            orchardId, "ORCH-01", "Orchard 1", OrchardStatus.Inactive, false, null, [], [], [], []);

        var renamedMap = populatedMap with { OrchardName = "Renamed Orchard" };
        var clearedPosition = posWithPlant with { CurrentPlant = null };

        Assert.Multiple(() =>
        {
            Assert.That(populatedMap.Boundary, Is.SameAs(_mapBoundaryDto));
            Assert.That(populatedMap.Zones[0], Is.SameAs(zoneDto));
            Assert.That(populatedMap.Rows[0], Is.SameAs(rowDto));
            Assert.That(populatedMap.Positions[0].CurrentPlant, Is.SameAs(plantDto));
            Assert.That(populatedMap.Positions[1].CurrentPlant, Is.Null);
            Assert.That(layersDto.TruncatedLayers, Has.Count.EqualTo(1));
            Assert.That(bbox.MinLongitude, Is.EqualTo(106.1));
            Assert.That(bbox.MaxLatitude, Is.EqualTo(10.4));

            Assert.That(emptyMap.HasBoundary, Is.False);
            Assert.That(emptyMap.Boundary, Is.Null);
            Assert.That(emptyMap.Zones, Is.Empty);
            Assert.That(emptyMap.Rows, Is.Empty);
            Assert.That(emptyMap.Positions, Is.Empty);
            Assert.That(emptyMap.TruncatedLayers, Is.Empty);

            Assert.That(renamedMap.OrchardName, Is.EqualTo("Renamed Orchard"));
            Assert.That(renamedMap.OrchardCode, Is.EqualTo("ORCH-01"));
            Assert.That(renamedMap.Boundary, Is.SameAs(_mapBoundaryDto));
            Assert.That(clearedPosition.CurrentPlant, Is.Null);
            Assert.That(clearedPosition.Id, Is.EqualTo(posId1));
        });
    }

    // =========================================================================
    // Orchard-Search.md Parity Gaps (UT-SRC-010, 011, 015, 016)
    // =========================================================================

    // UT-SRC-010: Inactive orchard allows object search per SPEC 15.3
    [Test]
    public async Task SearchOrchardObjectsHandler_WhenOrchardIsInactive_ShouldSearchAndReturnItems()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var rowLine = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var matchingRow = new MapSearchRowDto(Guid.NewGuid(), Guid.NewGuid(), "ZN-01", "ROW-01", "Row One", rowLine);

        var queries = new FakeOrchardMapQueries
        {
            SearchResult = new MapSearchItemsDto([], [matchingRow], [], [], [])
        };
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderDto(orchardId, "ORC-INACT", "Dormant Orchard", OrchardStatus.Inactive, _mapBoundaryDto);

        var handler = new SearchOrchardObjectsQueryHandler(queries, new FakeCurrentUser(ownerId));
        var result = await handler.Handle(
            new SearchOrchardObjectsQuery("ROW", null, null, null, null, null),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.HasBoundary, Is.True);
            Assert.That(result.Value.Rows, Has.Count.EqualTo(1));
            Assert.That(result.Value.Rows[0], Is.EqualTo(matchingRow));
            Assert.That(queries.SearchCallCount, Is.EqualTo(1));
            Assert.That(queries.LastSearchOrchardId, Is.EqualTo(orchardId));
        });
    }

    // UT-SRC-011 gap: only RowId or only VarietyId passes validation
    [Test]
    public void SearchOrchardObjectsValidator_WhenOnlyRowIdOrOnlyVarietyIdProvided_ShouldPass()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        validator.TestValidate(new SearchOrchardObjectsQuery(null, null, Guid.NewGuid(), null, null, null))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, Guid.NewGuid(), null, null))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-SRC-015: combined criteria, all criteria populated, 100-char + ObjectTypes, Vietnamese diacritics
    [Test]
    public void SearchOrchardObjectsValidator_MultiCriteriaMaxLengthAndDiacritics_ShouldPass()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        validator.TestValidate(new SearchOrchardObjectsQuery("ROW", Guid.NewGuid(), null, null, null, null))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(
            "Pomelo",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            [PlantLifecycleStatus.Active, PlantLifecycleStatus.Removed],
            _searchAllTypes))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery(
            new string('a', 100),
            null,
            null,
            null,
            null,
            [OrchardObjectType.Zone, OrchardObjectType.Plant]))
            .ShouldNotHaveAnyValidationErrors();

        validator.TestValidate(new SearchOrchardObjectsQuery("B\u01b0\u1edfi Di\u1ec5n", null, null, null, null, null))
            .ShouldNotHaveAnyValidationErrors();
    }

    // UT-SRC-016: MapSearchResultDto, child search DTOs, DateOnly fields, nullability, shallow 'with' semantics
    [Test]
    public void OrchardSearchDtos_ConstructionNullabilityDateOnlyAndShallowWith_ShouldPreserveContract()
    {
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var posId1 = Guid.NewGuid();
        var posId2 = Guid.NewGuid();
        var plantId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var plantingDate = new DateOnly(2026, 9, 1);
        var effectiveDate = new DateOnly(2026, 10, 15);

        var lineDto = new MapGeoJsonLineStringDto("LineString", [[106.1, 10.1], [106.2, 10.2]]);
        var pointDto = new MapGeoJsonPointDto("Point", [106.15, 10.15]);
        var currentPlant = new MapPlantDto(plantId, varietyId, "Pomelo", PlantLifecycleStatus.Active, plantingDate);
        var searchZone = new MapSearchZoneDto(zoneId, "ZN-01", "Zone 1", _mapBoundaryDto);
        var searchRow = new MapSearchRowDto(rowId, zoneId, "ZN-01", "RW-01", "Row 1", lineDto);
        var searchPosWithPlant = new MapSearchPositionDto(posId1, zoneId, "ZN-01", rowId, "RW-01", 1, pointDto, currentPlant);
        var searchPosNoPlant = new MapSearchPositionDto(posId2, zoneId, "ZN-01", rowId, "RW-01", 2, pointDto, null);
        var searchPlantActive = new MapSearchPlantDto(
            plantId, zoneId, "ZN-01", rowId, "RW-01", posId1, 1, varietyId, "VR-01", "Pomelo",
            PlantLifecycleStatus.Active, plantingDate, plantingDate, pointDto);
        var searchPlantRemoved = new MapSearchPlantDto(
            Guid.NewGuid(), zoneId, "ZN-01", rowId, "RW-01", posId2, 2, varietyId, "VR-01", "Pomelo",
            PlantLifecycleStatus.Removed, plantingDate, effectiveDate, pointDto);

        var searchCriteria = new OrchardSearchCriteria(
            "Pomelo", zoneId, rowId, varietyId, [PlantLifecycleStatus.Active], _searchAllTypes);

        var populatedResult = new MapSearchResultDto(
            true, [searchZone], [searchRow], [searchPosWithPlant, searchPosNoPlant],
            [searchPlantActive, searchPlantRemoved], [OrchardObjectType.Plant]);
        var emptyResult = new MapSearchResultDto(false, [], [], [], [], []);

        var copiedResult = populatedResult with { HasBoundary = false };
        var copiedPos = searchPosWithPlant with { CurrentPlant = null };
        var copiedPlant = searchPlantActive with { LifecycleStatus = PlantLifecycleStatus.Ended };
        var copiedCriteria = searchCriteria with { SearchTerm = "Updated" };

        Assert.Multiple(() =>
        {
            Assert.That(populatedResult.HasBoundary, Is.True);
            Assert.That(populatedResult.Positions[0].CurrentPlant, Is.SameAs(currentPlant));
            Assert.That(populatedResult.Positions[1].CurrentPlant, Is.Null);
            Assert.That(searchPlantRemoved.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(searchPlantRemoved.PlantingDate, Is.EqualTo(plantingDate));
            Assert.That(searchPlantRemoved.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(searchPlantRemoved.Location, Is.SameAs(pointDto));

            Assert.That(emptyResult.HasBoundary, Is.False);
            Assert.That(emptyResult.Zones, Is.Empty);
            Assert.That(emptyResult.Rows, Is.Empty);
            Assert.That(emptyResult.Positions, Is.Empty);
            Assert.That(emptyResult.Plants, Is.Empty);
            Assert.That(emptyResult.TruncatedTypes, Is.Empty);

            Assert.That(copiedResult.HasBoundary, Is.False);
            Assert.That(copiedResult.Zones, Has.Count.EqualTo(1));
            Assert.That(copiedPos.CurrentPlant, Is.Null);
            Assert.That(copiedPos.Id, Is.EqualTo(posId1));
            Assert.That(copiedPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Ended));
            Assert.That(copiedCriteria.SearchTerm, Is.EqualTo("Updated"));
            Assert.That(copiedCriteria.ZoneId, Is.EqualTo(zoneId));
        });
    }

    // =========================================================================
    // Plant-Registration.md Parity Gaps (UT-PLG-005 .. UT-PLG-029)
    // =========================================================================

    // UT-PLG-005 (Application portion): PlantChangeHistory.InitialRegistration + RegisterPlantsResponseDto
    [Test]
    public void PlantChangeHistory_InitialRegistrationAndResponseDto_ShouldProduceExpectedAuditAndDtoValues()
    {
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var activePlant = Plant.Create(posId, varietyId, _defaultPlantingDate, _fixedVnToday, "  Active note  ").Value;
        var deadPlant = Plant.CreateHistorical(
            posId, varietyId, _defaultPlantingDate, PlantLifecycleStatus.Dead, new DateOnly(2026, 11, 4),
            _fixedVnToday, "  Blight damage  ", "  Survey note  ").Value;

        var activeHistory = PlantChangeHistory.InitialRegistration(activePlant, userId, _fixedUtcNow);
        var deadHistory = PlantChangeHistory.InitialRegistration(deadPlant, userId, _fixedUtcNow);

        using var activeDoc = JsonDocument.Parse(activeHistory.NewValues!);
        using var deadDoc = JsonDocument.Parse(deadHistory.NewValues!);

        Guid[] plantIds = [activePlant.Id];
        Guid[] posIds = [posId];
        var dto = new RegisterPlantsResponseDto(1, plantIds, posIds, 0, []);

        Assert.Multiple(() =>
        {
            Assert.That(activeHistory.EntityType, Is.EqualTo("Plant"));
            Assert.That(activeHistory.EntityId, Is.EqualTo(activePlant.Id));
            Assert.That(activeHistory.Action, Is.EqualTo("Create"));
            Assert.That(activeHistory.ChangedFields, Is.EqualTo("PlantPositionId,VarietyId,PlantingDate,LifecycleStatus,StatusEffectiveDate,StatusReason,Notes"));
            Assert.That(activeHistory.OldValues, Is.Null);
            Assert.That(activeHistory.Reason, Is.Null);
            Assert.That(activeHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(activeHistory.ChangedBy, Is.EqualTo(userId));
            Assert.That(activeHistory.ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(activeHistory.ClientIp, Is.Null);
            Assert.That(activeDoc.RootElement.GetProperty("plantPositionId").GetGuid(), Is.EqualTo(posId));
            Assert.That(activeDoc.RootElement.GetProperty("varietyId").GetGuid(), Is.EqualTo(varietyId));
            Assert.That(activeDoc.RootElement.GetProperty("plantingDate").GetString(), Is.EqualTo("2026-11-01"));
            Assert.That(activeDoc.RootElement.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(activeDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-11-01"));
            Assert.That(activeDoc.RootElement.GetProperty("statusReason").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(activeDoc.RootElement.GetProperty("notes").GetString(), Is.EqualTo("Active note"));

            Assert.That(deadHistory.Reason, Is.EqualTo("Blight damage"));
            Assert.That(deadHistory.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(deadDoc.RootElement.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Dead"));
            Assert.That(deadDoc.RootElement.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo("2026-11-04"));
            Assert.That(deadDoc.RootElement.GetProperty("statusReason").GetString(), Is.EqualTo("Blight damage"));
            Assert.That(deadDoc.RootElement.GetProperty("notes").GetString(), Is.EqualTo("Survey note"));

            Assert.That(dto.RegisteredCount, Is.EqualTo(1));
            Assert.That(dto.RegisteredPlantIds, Is.EqualTo(plantIds));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(posIds));
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
        });
    }

    // UT-PLG-009 gap: valid AllEmptyInRow and explicit Active with StatusEffectiveDate == PlantingDate
    [Test]
    public void RegisterPlantsValidator_AllEmptyInRowAndExplicitActiveMatchingEffectiveDate_ShouldPass()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));

        var allEmptyCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: Guid.NewGuid(),
            RowId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: _defaultPlantingDate);

        var selectedExplicitActiveCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate,
            InitialStatus: PlantLifecycleStatus.Active,
            StatusEffectiveDate: _defaultPlantingDate);

        validator.TestValidate(allEmptyCmd).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(selectedExplicitActiveCmd).ShouldNotHaveAnyValidationErrors();
    }

    // UT-PLG-011 gap: SelectedPositions PositionIds == null emits BOTH Required and ungated Empty
    [Test]
    public void RegisterPlantsValidator_SelectedModeWhenPositionIdsIsNull_ShouldEmitRequiredAndEmptyErrors()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var command = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: null,
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        var result = validator.TestValidate(command);
        var posIdCodes = result.Errors
            .Where(e => string.Equals(e.PropertyName, nameof(RegisterPlantsCommand.PositionIds), StringComparison.Ordinal))
            .Select(e => e.ErrorCode)
            .ToArray();

        Assert.That(posIdCodes, Is.EqualTo(_positionIdsNullErrorCodes));
    }

    // UT-PLG-012 gap: inclusive bounds 1 and 500 distinct non-empty PositionIds pass
    [TestCase(1)]
    [TestCase(500)]
    public void RegisterPlantsValidator_SelectedModeAtPositionIdsBounds_ShouldPass(int count)
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var ids = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        var command = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: ids,
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    // UT-PLG-013 gap: AllEmptyInRow PositionIds=[] rejected & non-null ConfirmationSnapshotToken (''/'   '/43-char) rejected
    [Test]
    public void RegisterPlantsValidator_AllEmptyEmptyListAndNonNullTokens_ShouldFailWithNotAllowed()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: Guid.NewGuid(),
            RowId: Guid.NewGuid(),
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(baseCmd with { PositionIds = [] })
            .ShouldHaveValidationErrorFor(x => x.PositionIds)
            .WithErrorCode(RegisterPlantsValidationCodes.PositionIdsNotAllowed);

        validator.TestValidate(baseCmd with { ConfirmationSnapshotToken = null })
            .ShouldNotHaveAnyValidationErrors();

        string[] disallowedTokens = [string.Empty, "   ", new string('A', 43)];
        foreach (var badToken in disallowedTokens)
        {
            validator.TestValidate(baseCmd with { ConfirmationSnapshotToken = badToken })
                .ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
                .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed);
        }
    }

    // UT-PLG-014 gap: ConfirmRemaining=true with ''/'   ' emits Required + Invalid; ConfirmRemaining=false with ''/'   ' emits NotAllowed
    [Test]
    public void RegisterPlantsValidator_SelectedModeBlankConfirmationTokens_ShouldEmitExactErrors()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        foreach (var blankToken in _blankNonNullStrings)
        {
            var confirmingRes = validator.TestValidate(baseCmd with { ConfirmRemaining = true, ConfirmationSnapshotToken = blankToken });
            var confirmingCodes = confirmingRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(RegisterPlantsCommand.ConfirmationSnapshotToken), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(confirmingCodes, Is.EqualTo(_confirmationTokenBlankErrorCodes));

            validator.TestValidate(baseCmd with { ConfirmRemaining = false, ConfirmationSnapshotToken = blankToken })
                .ShouldHaveValidationErrorFor(x => x.ConfirmationSnapshotToken)
                .WithErrorCode(RegisterPlantsValidationCodes.ConfirmationSnapshotTokenNotAllowed);
        }
    }

    // UT-PLG-016 gap: Active with '   ' StatusReason passes; Dead/Removed/Ended with null/''/'   ' fails
    [Test]
    public void RegisterPlantsValidator_StatusReasonWhitespaceAndNonActiveEmpty_ShouldMatchRules()
    {
        var validator = new RegisterPlantsCommandValidator(new FakeTimeProvider(_fixedUtcNow));
        var baseCmd = new RegisterPlantsCommand(
            Guid.NewGuid(),
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        validator.TestValidate(baseCmd with { InitialStatus = PlantLifecycleStatus.Active, StatusReason = "   " })
            .ShouldNotHaveValidationErrorFor(x => x.StatusReason);

        validator.TestValidate(baseCmd with { InitialStatus = null, StatusReason = "   " })
            .ShouldNotHaveValidationErrorFor(x => x.StatusReason);

        foreach (var nonActive in _nonActiveStatuses)
        {
            foreach (var blankReason in _blankNullableStrings)
            {
                validator.TestValidate(baseCmd with
                {
                    InitialStatus = nonActive,
                    StatusEffectiveDate = _defaultPlantingDate,
                    StatusReason = blankReason
                })
                .ShouldHaveValidationErrorFor(x => x.StatusReason)
                .WithErrorCode(RegisterPlantsValidationCodes.StatusReasonRequired);
            }
        }
    }

    // UT-PLG-018 gap: explicitly assert zero Plant and ChangeHistory writes across orchard access/inactive guards
    [Test]
    public async Task RegisterPlantsHandler_OrchardGuards_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        var ownerHandler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));
        var foreignHandler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(Guid.NewGuid()), new FakeTimeProvider(_fixedUtcNow));

        var missingRes = await ownerHandler.Handle(cmd with { OrchardId = Guid.NewGuid() }, CancellationToken.None);
        var foreignRes = await foreignHandler.Handle(cmd, CancellationToken.None);
        orchard.Deactivate("Inactive");
        var inactiveRes = await ownerHandler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(missingRes.IsFailure, Is.True);
            Assert.That(missingRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(foreignRes.IsFailure, Is.True);
            Assert.That(foreignRes.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(inactiveRes.IsFailure, Is.True);
            Assert.That(inactiveRes.Error, Is.EqualTo(MemberOrchardErrors.OrchardInactive));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-019 gap: AllEmptyInRow when zone vertex count is present, but ExistsInZoneAsync returns false -> PlantingRow.NotFound
    [Test]
    public async Task RegisterPlantsHandler_AllEmptyZoneExistsButRowNotInZone_ShouldReturnRowNotFoundWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zoneId = Guid.NewGuid();
        var foreignRowId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 4 };
        var rowRepo = new FakePlantingRowRepository();
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.AllEmptyInRow,
                PositionIds: null,
                ZoneId: zoneId,
                RowId: foreignRowId,
                VarietyId: Guid.NewGuid(),
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantingRowErrors.NotFoundCode));
            Assert.That(rowRepo.ExistsInZoneCallCount, Is.EqualTo(1));
            Assert.That(rowRepo.GetByIdCallCount, Is.EqualTo(0));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-020 gap: explicitly assert zero Plant and ChangeHistory writes on Variety.NotFound / Variety.Inactive
    [Test]
    public async Task RegisterPlantsHandler_VarietyGuards_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryDto(posId, Guid.NewGuid(), "1"));
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [posId],
            ZoneId: null,
            RowId: null,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        var notFoundRes = await handler.Handle(cmd, CancellationToken.None);
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Inactive;
        var inactiveRes = await handler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(notFoundRes.IsFailure, Is.True);
            Assert.That(notFoundRes.Error.Code, Is.EqualTo(VarietyErrors.NotFoundCode));
            Assert.That(inactiveRes.IsFailure, Is.True);
            Assert.That(inactiveRes.Error, Is.EqualTo(VarietyErrors.Inactive));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-021 gap: mixed [neverUsed, historicalEmpty, active] batch enforces Policy 2A priority without writes
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeMixedWithHistoricalEmpty_ShouldRejectWholeBatchWithPolicy2A()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var neverUsedId = Guid.NewGuid();
        var historicalEmptyId = Guid.NewGuid();
        var activeOccupiedId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryDto(neverUsedId, rowId, "1"),
            new PlantPositionSummaryDto(historicalEmptyId, rowId, "2"),
            new PlantPositionSummaryDto(activeOccupiedId, rowId, "3")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationDto(neverUsedId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationDto(historicalEmptyId, "2", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: true),
            new PositionPlantClassificationDto(activeOccupiedId, "3", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [neverUsedId, historicalEmptyId, activeOccupiedId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Guid[] expectedRequiresReplacement = [historicalEmptyId];
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<PositionRequiresReplacementError>());
            var policyError = (PositionRequiresReplacementError)result.Error;
            Assert.That(policyError.Code, Is.EqualTo(PlantErrors.PositionRequiresReplacementCode));
            Assert.That(policyError.RequiresReplacementPositionIds, Is.EqualTo(expectedRequiresReplacement));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-022 gap: explicitly assert zero writes when mixed selection requires confirmation
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeConfirmationRequired_ShouldWriteZeroPlantsAndHistories()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var emptyId = Guid.NewGuid();
        var occupiedId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryDto(emptyId, rowId, "1"),
            new PlantPositionSummaryDto(occupiedId, rowId, "2")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationDto(emptyId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationDto(occupiedId, "2", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [emptyId, occupiedId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.InstanceOf<OccupiedPositionsConfirmationRequiredError>());
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-024 gap: multiple unsorted occupied & empty positions sort both output lists ascending with 1:1 plant/history alignment
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeMultiUnsortedConfirmed_ShouldSortAndAlignRegisteredAndSkipped()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        Guid[] rawPool = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var sortedPool = rawPool.OrderBy(id => id).ToArray();

        var emptyLow = sortedPool[0];
        var occLow = sortedPool[1];
        var emptyHigh = sortedPool[2];
        var occHigh = sortedPool[3];
        Guid[] submittedDescending = [occHigh, emptyHigh, occLow, emptyLow];

        var classifications = new List<PositionPlantClassificationDto>
        {
            new(occHigh, "4", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionA, HasAnyHistory: true),
            new(emptyHigh, "3", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new(occLow, "2", IsOccupied: true, ActivePlantId: Guid.NewGuid(), ActivePlantRowVersion: _rowVersionB, HasAnyHistory: true),
            new(emptyLow, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        };

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(submittedDescending.Select((id, i) => new PlantPositionSummaryDto(id, rowId, $"POS-{i}")));
        plantQueries.PositionClassifications.AddRange(classifications);
        var historyRepo = new FakeChangeHistoryRepository();

        var token = PlantRegistrationSnapshotHelper.ComputeToken(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            zoneId: null,
            rowId: null,
            varietyId,
            _defaultPlantingDate,
            PlantLifecycleStatus.Active,
            _defaultPlantingDate,
            statusReason: null,
            notes: null,
            classifications);

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: submittedDescending,
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                ConfirmRemaining: true,
                ConfirmationSnapshotToken: token),
            CancellationToken.None);

        Guid[] expectedEmptySorted = [emptyLow, emptyHigh];
        Guid[] expectedOccupiedSorted = [occLow, occHigh];

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var dto = result.Value;
            Assert.That(dto.RegisteredCount, Is.EqualTo(2));
            Assert.That(dto.RegisteredPositionIds, Is.EqualTo(expectedEmptySorted));
            Assert.That(dto.RegisteredPositionIds, Is.Ordered);
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(2));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.EqualTo(expectedOccupiedSorted));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Ordered);
            Assert.That(dto.RegisteredPlantIds, Has.Count.EqualTo(2));
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(2));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(2));

            for (var i = 0; i < 2; i++)
            {
                Assert.That(plantRepo.Plants[i].Id, Is.EqualTo(dto.RegisteredPlantIds[i]));
                Assert.That(plantRepo.Plants[i].PlantPositionId, Is.EqualTo(dto.RegisteredPositionIds[i]));
                Assert.That(historyRepo.Histories[i].EntityId, Is.EqualTo(dto.RegisteredPlantIds[i]));
            }
        });
    }

    // UT-PLG-025 gap: reverse probe drift (scalar > 0, projection empty) + zero writes on RowHasNoPositions & 501 count
    [Test]
    public async Task RegisterPlantsHandler_AllEmptyReverseProbeDriftAndZeroWrites_ShouldReturnConflictsWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var zoneId = Guid.NewGuid();
        var row = PlantingRow.Create(zoneId, "ROW-01", "Row 1", CreateRowLine());
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var zoneRepo = new FakeZoneRepository { CustomVertexCount = 4 };
        var rowRepo = new FakePlantingRowRepository();
        rowRepo.PlantingRows.Add(row);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, zoneRepo, rowRepo, plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.AllEmptyInRow,
            PositionIds: null,
            ZoneId: zoneId,
            RowId: row.Id,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        plantQueries.TotalPositionCountResponse = 0;
        var noPositionsRes = await handler.Handle(cmd, CancellationToken.None);

        plantQueries.TotalPositionCountResponse = 501;
        plantQueries.CandidatePositionCountResponse = 501;
        var over500Res = await handler.Handle(cmd, CancellationToken.None);

        plantQueries.TotalPositionCountResponse = 5;
        plantQueries.CandidatePositionCountResponse = 3;
        plantQueries.RowCandidatePositions.Clear();
        var reverseDriftRes = await handler.Handle(cmd, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(noPositionsRes.IsFailure, Is.True);
            Assert.That(noPositionsRes.Error, Is.EqualTo(PlantErrors.RowHasNoPositions));
            Assert.That(over500Res.IsFailure, Is.True);
            Assert.That(over500Res.Error, Is.EqualTo(PlantErrors.BatchSizeExceeded));
            Assert.That(reverseDriftRes.IsFailure, Is.True);
            Assert.That(reverseDriftRes.Error, Is.InstanceOf<AllPositionsOccupiedError>());
            var occErr = (AllPositionsOccupiedError)reverseDriftRes.Error;
            Assert.That(occErr.RowId, Is.EqualTo(row.Id));
            Assert.That(occErr.OccupiedCount, Is.EqualTo(5L));
            Assert.That(occErr.OccupiedPositionIds, Is.Null);
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });
    }

    // UT-PLG-026 gap: direct handler validator-bypass 5 Domain errors + Active status bypass ignoring mismatched date/reason
    [Test]
    public async Task RegisterPlantsHandler_ValidatorBypassDomainErrorsAndActiveFieldIgnore_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var posId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryDto(posId, Guid.NewGuid(), "1"));
        plantQueries.PositionClassifications.Add(
            new PositionPlantClassificationDto(posId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var baseCmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [posId],
            ZoneId: null,
            RowId: null,
            VarietyId: varietyId,
            PlantingDate: _defaultPlantingDate);

        var futurePlantingRes = await handler.Handle(
            baseCmd with { PlantingDate = _fixedVnToday.AddDays(1) }, CancellationToken.None);
        var invalidEnumRes = await handler.Handle(
            baseCmd with { InitialStatus = (PlantLifecycleStatus)99, StatusEffectiveDate = _defaultPlantingDate, StatusReason = "Dead" },
            CancellationToken.None);
        var effectiveBeforePlantingRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _defaultPlantingDate.AddDays(-1), StatusReason = "Dead" },
            CancellationToken.None);
        var effectiveInFutureRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _fixedVnToday.AddDays(1), StatusReason = "Dead" },
            CancellationToken.None);
        var missingReasonRes = await handler.Handle(
            baseCmd with { InitialStatus = PlantLifecycleStatus.Dead, StatusEffectiveDate = _defaultPlantingDate, StatusReason = "   " },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(futurePlantingRes.IsFailure, Is.True);
            Assert.That(futurePlantingRes.Error, Is.EqualTo(PlantErrors.PlantingDateInFuture));
            Assert.That(invalidEnumRes.IsFailure, Is.True);
            Assert.That(invalidEnumRes.Error, Is.EqualTo(PlantErrors.InvalidLifecycleStatus));
            Assert.That(effectiveBeforePlantingRes.IsFailure, Is.True);
            Assert.That(effectiveBeforePlantingRes.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateBeforePlantingDate));
            Assert.That(effectiveInFutureRes.IsFailure, Is.True);
            Assert.That(effectiveInFutureRes.Error, Is.EqualTo(PlantErrors.StatusEffectiveDateInFuture));
            Assert.That(missingReasonRes.IsFailure, Is.True);
            Assert.That(missingReasonRes.Error, Is.EqualTo(PlantErrors.StatusReasonRequired));
            Assert.That(plantRepo.Plants, Is.Empty);
            Assert.That(historyRepo.Histories, Is.Empty);
        });

        var activeBypassRes = await handler.Handle(
            baseCmd with
            {
                InitialStatus = PlantLifecycleStatus.Active,
                StatusEffectiveDate = _defaultPlantingDate.AddDays(-5),
                StatusReason = "Ignored by handler"
            },
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeBypassRes.IsSuccess, Is.True);
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(1));
            Assert.That(plantRepo.Plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plantRepo.Plants[0].StatusEffectiveDate, Is.EqualTo(_defaultPlantingDate));
            Assert.That(plantRepo.Plants[0].StatusReason, Is.Null);
            Assert.That(historyRepo.Histories.Single().Reason, Is.Null);
        });
    }

    // UT-PLG-027 gap: Active SkippedOccupiedCount==0 / StatusReason==null / Reason==null & Dead ChangedAt
    [Test]
    public async Task RegisterPlantsHandler_SelectedModeActiveAndDeadAuditDetails_ShouldMatchContract()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var varietyId = Guid.NewGuid();
        var posActiveId = Guid.NewGuid();
        var posDeadId = Guid.NewGuid();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        plantQueries.PositionsInOrchard.AddRange(
        [
            new PlantPositionSummaryDto(posActiveId, Guid.NewGuid(), "1"),
            new PlantPositionSummaryDto(posDeadId, Guid.NewGuid(), "2")
        ]);
        plantQueries.PositionClassifications.AddRange(
        [
            new PositionPlantClassificationDto(posActiveId, "1", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false),
            new PositionPlantClassificationDto(posDeadId, "2", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false)
        ]);
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var activeRes = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [posActiveId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                Notes: "  Healthy sapling  "),
            CancellationToken.None);

        var deadEffective = new DateOnly(2026, 11, 3);
        var deadRes = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: [posDeadId],
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate,
                InitialStatus: PlantLifecycleStatus.Dead,
                StatusEffectiveDate: deadEffective,
                StatusReason: "  Root rot  ",
                Notes: "  Historical note  "),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(activeRes.IsSuccess, Is.True);
            Assert.That(activeRes.Value.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(activeRes.Value.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants[0].Notes, Is.EqualTo("Healthy sapling"));
            Assert.That(plantRepo.Plants[0].StatusReason, Is.Null);
            Assert.That(historyRepo.Histories[0].Reason, Is.Null);
            Assert.That(historyRepo.Histories[0].ChangedAt, Is.EqualTo(_fixedUtcNow));

            Assert.That(deadRes.IsSuccess, Is.True);
            Assert.That(deadRes.Value.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(deadRes.Value.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants[1].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plantRepo.Plants[1].StatusReason, Is.EqualTo("Root rot"));
            Assert.That(plantRepo.Plants[1].Notes, Is.EqualTo("Historical note"));
            Assert.That(historyRepo.Histories[1].Reason, Is.EqualTo("Root rot"));
            Assert.That(historyRepo.Histories[1].ChangedAt, Is.EqualTo(_fixedUtcNow));
            Assert.That(historyRepo.Histories[1].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(historyRepo.Histories[1].ChangedBy, Is.EqualTo(ownerId));
        });
    }

    // UT-PLG-028 gap: SelectedPositions max batch boundary (500 unsorted positions) sorted & 1:1 aligned
    [Test]
    public async Task RegisterPlantsHandler_SelectedMode500UnsortedPositions_ShouldSortAndAlign1To1()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var descendingIds = Enumerable.Range(0, 500)
            .Select(_ => Guid.NewGuid())
            .OrderByDescending(id => id)
            .ToArray();

        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var plantQueries = new FakePlantQueries();
        plantQueries.VarietyStatuses[varietyId] = MasterDataStatus.Active;
        for (var i = 0; i < descendingIds.Length; i++)
        {
            var id = descendingIds[i];
            plantQueries.PositionsInOrchard.Add(new PlantPositionSummaryDto(id, rowId, $"P-{i:D3}"));
            plantQueries.PositionClassifications.Add(
                new PositionPlantClassificationDto(id, $"P-{i:D3}", IsOccupied: false, ActivePlantId: null, ActivePlantRowVersion: null, HasAnyHistory: false));
        }
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, plantQueries,
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        var result = await handler.Handle(
            new RegisterPlantsCommand(
                orchard.Id,
                RegisterPlantsRegistrationMode.SelectedPositions,
                PositionIds: descendingIds,
                ZoneId: null,
                RowId: null,
                VarietyId: varietyId,
                PlantingDate: _defaultPlantingDate),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var dto = result.Value;
            Assert.That(dto.RegisteredCount, Is.EqualTo(500));
            Assert.That(dto.RegisteredPlantIds, Has.Count.EqualTo(500));
            Assert.That(dto.RegisteredPositionIds, Has.Count.EqualTo(500));
            Assert.That(dto.RegisteredPositionIds, Is.Ordered);
            Assert.That(dto.SkippedOccupiedCount, Is.EqualTo(0));
            Assert.That(dto.SkippedOccupiedPositionIds, Is.Empty);
            Assert.That(plantRepo.Plants, Has.Count.EqualTo(500));
            Assert.That(historyRepo.Histories, Has.Count.EqualTo(500));

            for (var i = 0; i < 500; i++)
            {
                Assert.That(plantRepo.Plants[i].Id, Is.EqualTo(dto.RegisteredPlantIds[i]));
                Assert.That(plantRepo.Plants[i].PlantPositionId, Is.EqualTo(dto.RegisteredPositionIds[i]));
                Assert.That(historyRepo.Histories[i].EntityId, Is.EqualTo(dto.RegisteredPlantIds[i]));
            }
        });
    }

    // UT-PLG-029 (Application portion): pre-cancelled CancellationToken throws OperationCanceledException with zero writes
    [Test]
    public void RegisterPlantsHandler_WhenCancellationRequested_ShouldThrowOperationCanceledExceptionWithoutWrites()
    {
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("ORC-01", "Orchard 1", "Ben Tre", ownerId: ownerId);
        var orchardRepo = new FakeMemberOrchardRepository();
        orchardRepo.Orchards.Add(orchard);
        var plantRepo = new FakePlantRepository();
        var historyRepo = new FakeChangeHistoryRepository();

        var handler = new RegisterPlantsCommandHandler(
            orchardRepo, new FakeZoneRepository(), new FakePlantingRowRepository(), plantRepo, new FakePlantQueries(),
            historyRepo, new FakeCurrentUser(ownerId), new FakeTimeProvider(_fixedUtcNow));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new RegisterPlantsCommand(
            orchard.Id,
            RegisterPlantsRegistrationMode.SelectedPositions,
            PositionIds: [Guid.NewGuid()],
            ZoneId: null,
            RowId: null,
            VarietyId: Guid.NewGuid(),
            PlantingDate: _defaultPlantingDate);

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await handler.Handle(cmd, cts.Token));
        Assert.That(plantRepo.Plants, Is.Empty);
        Assert.That(historyRepo.Histories, Is.Empty);
    }
}
