using System.Text.Json;
using FluentValidation.TestHelper;
using HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;
using HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetPlantPositions;
using HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsMapSearchRegParityGapTests
{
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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        SetZoneRowVersion(zone, _rowVersionA);
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
        var appendRow = PlantingRow.Create(zone.Id, "Row 2", CreateRowLine());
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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        SetZoneRowVersion(zone, _rowVersionA);
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
        var itemDto = new PlantPositionTotalStateResponse(
            p1.Id, 1, new PositionCoordinates(105.2, 10.2), () => dynamicRowVersion, false, "Created");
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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());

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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
                orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinates(105.35, 10.45), rvBase64),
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
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(-180.0, -90.0), validRv))
            .ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(180.0, 90.0), validRv))
            .ShouldNotHaveAnyValidationErrors();

        foreach (var badLat in _outOfRangeLatitudes)
        {
            validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(105.5, badLat), validRv))
                .ShouldHaveValidationErrorFor(x => x.Coordinates.Latitude)
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange);
        }

        foreach (var nonFinite in _nonFiniteDoubles)
        {
            var lonRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(nonFinite, 10.5), validRv));
            var lonCodes = lonRes.Errors
                .Where(e => string.Equals(e.PropertyName, "Coordinates.Longitude", StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(lonCodes, Is.EqualTo(_longitudeDualErrorCodes));

            var latRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(105.5, nonFinite), validRv));
            var latCodes = latRes.Errors
                .Where(e => string.Equals(e.PropertyName, "Coordinates.Latitude", StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(latCodes, Is.EqualTo(_latitudeDualErrorCodes));
        }

        foreach (var blankRv in _blankNullableStrings)
        {
            var rvRes = validator.TestValidate(new CorrectPlantPositionCoordinatesCommand(
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new PositionCoordinates(105.5, 10.5), blankRv!));
            var rvCodes = rvRes.Errors
                .Where(e => string.Equals(e.PropertyName, nameof(CorrectPlantPositionCoordinatesCommand.RowVersion), StringComparison.Ordinal))
                .Select(e => e.ErrorCode)
                .ToArray();
            Assert.That(rvCodes, Is.EqualTo(_rowVersionMissingErrorCodes));
        }

        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
            new CorrectPlantPositionCoordinatesCommand(orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinates(105.3, 10.3), validRv),
            CancellationToken.None);

        Assert.That(exact500Result.IsSuccess, Is.True);
    }

    // UT-PLP-032: CorrectPlantPositionCoordinatesCommandValidator empty IDs and null Coordinates
    [Test]
    public void CorrectPlantPositionCoordinatesValidator_EmptyIdsAndNullCoordinates_ShouldEmitRequiredErrors()
    {
        var validator = new CorrectPlantPositionCoordinatesCommandValidator();
        var validRv = Convert.ToBase64String(_rowVersionA);
        var validCoords = new PositionCoordinates(105.5, 10.5);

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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
        var otherRow = PlantingRow.Create(zone.Id, "Row 2", CreateRowLine());
        var otherRowPos = PlantPosition.Create(otherRow.Id, 1, _geometryFactory.CreatePoint(new Coordinate(105.2, 10.2)));
        var validRv = Convert.ToBase64String(_rowVersionA);
        var validCoords = new PositionCoordinates(105.3, 10.3);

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
        var orchard = MemberOrchard.Create("Orchard 1", "Ben Tre", ownerId: ownerId);
        var zone = Zone.Create(orchard.Id, "Zone 1", CreateZonePolygon());
        var row = PlantingRow.Create(zone.Id, "Row 1", CreateRowLine());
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
                orchard.Id, zone.Id, row.Id, position.Id, new PositionCoordinates(105.3, 10.3), "not-valid-base64!"),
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

        var orderedItems = new List<PlantPositionListItemResponse>
        {
            new(Guid.NewGuid(), 1, new PositionCoordinates(105.2, 10.2), false, "rv1"),
            new(Guid.NewGuid(), 2, new PositionCoordinates(105.5, 10.5), true, "rv2"),
            new(Guid.NewGuid(), 3, new PositionCoordinates(105.8, 10.8), false, "rv3")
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
}
