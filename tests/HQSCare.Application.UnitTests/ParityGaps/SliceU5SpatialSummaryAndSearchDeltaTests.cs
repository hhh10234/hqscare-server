using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using MapGeoJsonPolygonDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonPolygon;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.OrchardMap.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed class SliceU5SpatialSummaryAndSearchDeltaTests
{
    private static readonly MapGeoJsonPolygonDto _mapBoundaryDto = new(
        "Polygon",
        [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private static readonly OrchardObjectType[] _zoneObjectTypes = [OrchardObjectType.Zone];
    private static readonly OrchardObjectType[] _rowObjectTypes = [OrchardObjectType.Row];
    private static readonly OrchardObjectType[] _positionObjectTypes = [OrchardObjectType.Position];
    private static readonly OrchardObjectType[] _plantObjectTypes = [OrchardObjectType.Plant];
    private static readonly PlantLifecycleStatus[] _activeStatuses = [PlantLifecycleStatus.Active];
    private static readonly PlantLifecycleStatus[] _deadStatuses = [PlantLifecycleStatus.Dead];
    private static readonly PlantLifecycleStatus[] _removedStatuses = [PlantLifecycleStatus.Removed];
    private static readonly PlantLifecycleStatus[] _endedStatuses = [PlantLifecycleStatus.Ended];

    private static SearchOrchardObjectsQueryHandler CreateSearchHandler(FakeOrchardMapQueries queries, Guid ownerId)
    {
        var provider = new TestServiceProvider();
        provider.Register<IOrchardMapQueries>(queries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(ownerId));
        return TestHandlerFactory.Create<SearchOrchardObjectsQueryHandler>(provider);
    }

    private static GetOrchardSpatialSummaryQueryHandler CreateSummaryHandler(FakeOrchardQueries queries, Guid ownerId)
    {
        var provider = new TestServiceProvider();
        provider.Register<IOrchardQueries>(queries);
        provider.Register<ICurrentUser>(new FakeCurrentUser(ownerId));
        return TestHandlerFactory.Create<GetOrchardSpatialSummaryQueryHandler>(provider);
    }

    [Test]
    public void UT_SRC_017_SearchOrchardObjectsValidator_AloneOccupancyOrFruitTypeId_ShouldValidate()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        var emptyPosTrue = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: true));
        emptyPosTrue.ShouldNotHaveAnyValidationErrors();

        var emptyPosFalse = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: false));
        emptyPosFalse.ShouldNotHaveAnyValidationErrors();

        var fruitIdOnly = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitTypeId: Guid.NewGuid()));
        fruitIdOnly.ShouldNotHaveAnyValidationErrors();

        var noCriteria = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null));
        noCriteria.ShouldHaveValidationErrorFor(q => q.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);

        var obsoleteKeyOnly = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, HasObsoleteFruitTypeQuery: true));
        obsoleteKeyOnly.ShouldNotHaveAnyValidationErrors();

        var combined = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, Guid.NewGuid(), null, null, IsEmptyPosition: true));
        combined.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_SRC_018_SearchOrchardObjectsHandler_IsEmptyPositionAndFruitTypeId_ShouldForwardCriteria()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardMapQueries();
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderResponse(orchardId, "Orchard Alpha", OrchardStatus.Active, _mapBoundaryDto);

        var handler = CreateSearchHandler(queries, ownerId);

        var emptyPosResult = await handler.Handle(
            new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: true),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(emptyPosResult.IsSuccess, Is.True);
            Assert.That(queries.LastSearchOrchardId, Is.EqualTo(orchardId));
            Assert.That(queries.LastSearchCriteria?.IsEmptyPosition, Is.True);
            Assert.That(queries.LastSearchCriteria?.FruitTypeId, Is.Null);
        });

        var fruitTypeId = Guid.NewGuid();
        var unknownFruitResult = await handler.Handle(
            new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitTypeId: fruitTypeId),
            CancellationToken.None);
        Assert.That(unknownFruitResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(queries.LastSearchCriteria?.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(queries.LastSearchCriteria?.IsEmptyPosition, Is.Null);
            Assert.That(unknownFruitResult.Value.HasBoundary, Is.True);
            Assert.That(unknownFruitResult.Value.Zones, Is.Empty);
            Assert.That(unknownFruitResult.Value.Rows, Is.Empty);
            Assert.That(unknownFruitResult.Value.Positions, Is.Empty);
            Assert.That(unknownFruitResult.Value.Plants, Is.Empty);
            Assert.That(unknownFruitResult.Value.TruncatedTypes, Is.Empty);
        });
    }

    [Test]
    public async Task UT_SUM_001_GetSpatialSummaryHandler_WhenOwnedOrchard_ShouldReturnSuccessAndForwardOwnerId()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(
                OrchardSpatialSummaryCalculator.BuildUnboundedSummary(orchardId, "Green Valley Orchard", null, null, null))
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, false),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.OrchardId, Is.EqualTo(orchardId));
            Assert.That(result.Value.OrchardName, Is.EqualTo("Green Valley Orchard"));
            Assert.That(queries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.SpatialSummaryCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_SUM_002_GetSpatialSummaryHandler_WhenAbsentOrForeignOrchard_ShouldReturnMaskedNotFoundWithoutInvokingQuery()
    {
        var ownerId = Guid.NewGuid();
        var foreignOrchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = false
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(foreignOrchardId, null, null, false),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(MemberOrchardErrors.NotFoundCode));
            Assert.That(queries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.SpatialSummaryCallCount, Is.Zero);
        });
    }

    [Test]
    public async Task UT_SUM_003_GetSpatialSummary_WhenBoundaryMissing_ShouldShortCircuitWithZeroMetricsAndNoTruncation()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();

        var unbounded = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            orchardId,
            "Unbounded Orchard",
            zoneId,
            varietyId,
            fruitTypeId);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(unbounded)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, zoneId, varietyId, false, fruitTypeId),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.HasBoundary, Is.False);
            Assert.That(dto.HasSpatialData, Is.False);
            Assert.That(dto.FilterApplied.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto.FilterApplied.VarietyId, Is.EqualTo(varietyId));
            Assert.That(dto.FilterApplied.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(dto.PhysicalMetrics.TotalZones, Is.Zero);
            Assert.That(dto.PhysicalMetrics.TotalPlantingRows, Is.Zero);
            Assert.That(dto.PhysicalMetrics.TotalTreePositions, Is.Zero);
            Assert.That(dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.Zero);
            Assert.That(dto.PhysicalMetrics.PhysicalEmptyPositions, Is.Zero);
            Assert.That(dto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.ActiveCount, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.DeadCount, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.RemovedCount, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.EndedCount, Is.Zero);
            Assert.That(dto.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown.TotalHistoricalPlantsCount, Is.Zero);
            Assert.That(dto.VarietyBreakdown, Is.Empty);
            Assert.That(dto.FruitTypeBreakdown, Is.Empty);
            Assert.That(dto.ZoneBreakdown, Is.Empty);
            Assert.That(dto.RowBreakdown, Is.Empty);
            Assert.That(dto.TotalZonesInScope, Is.Zero);
            Assert.That(dto.TotalRowsInScope, Is.Zero);
            Assert.That(dto.TotalVarietiesInScope, Is.Zero);
            Assert.That(dto.TotalFruitTypesInScope, Is.Zero);
            Assert.That(dto.IsZoneBreakdownTruncated, Is.False);
            Assert.That(dto.IsRowBreakdownTruncated, Is.False);
            Assert.That(dto.IsVarietyBreakdownTruncated, Is.False);
            Assert.That(dto.IsFruitTypeBreakdownTruncated, Is.False);
        });
    }

    [Test]
    public async Task UT_SUM_004_GetSpatialSummary_GraduatedEmptinessTier3ZonesWithoutRows_ShouldPreserveZoneBreakdowns()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var z1 = Guid.NewGuid();
        var z2 = Guid.NewGuid();

        var summary = new OrchardSpatialSummaryResponse(
            orchardId,
            "Tier 3 Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedResponse(null, null, null),
            new SpatialPhysicalMetricsResponse(2, 0, 0, 0, 0, 0m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsResponse(
                0,
                new SpatialPlantsLifecycleBreakdownResponse(
                    0, 0, 0, 0, 0,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Ended))),
            [],
            [],
            [
                new SpatialZoneBreakdownResponse(z1, "Zone 1", 0, 0, 0, 0, 0, OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z1)),
                new SpatialZoneBreakdownResponse(z2, "Zone 2", 0, 0, 0, 0, 0, OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z2))
            ],
            [],
            TotalZonesInScope: 2,
            TotalRowsInScope: 0,
            TotalVarietiesInScope: 0,
            TotalFruitTypesInScope: 0,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(summary)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, false),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.HasBoundary, Is.True);
            Assert.That(dto.HasSpatialData, Is.True);
            Assert.That(dto.PhysicalMetrics.TotalZones, Is.EqualTo(2));
            Assert.That(dto.PhysicalMetrics.TotalPlantingRows, Is.Zero);
            Assert.That(dto.ZoneBreakdown, Has.Count.EqualTo(2));
            Assert.That(dto.ZoneBreakdown.All(z => z.RowCount == 0 && z.TotalPositions == 0 && z.OccupiedPositions == 0 && z.ActivePlantCount == 0), Is.True);
        });
    }

    [Test]
    public async Task UT_SUM_005_GetSpatialSummary_10Tree4A6BOracle_ShouldPreservePhysicalDenominatorInvariant()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var varietyAId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();
        var pctA = OrchardSpatialSummaryCalculator.CalculatePercentage(4, 10);
        var occRate = OrchardSpatialSummaryCalculator.CalculatePercentage(10, 10);

        var oracleSummary = new OrchardSpatialSummaryResponse(
            orchardId,
            "Oracle Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedResponse(null, varietyAId, null),
            new SpatialPhysicalMetricsResponse(1, 2, 10, 10, 0, occRate, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsResponse(
                4,
                new SpatialPlantsLifecycleBreakdownResponse(
                    4, 0, 0, 0, 4,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, PlantLifecycleStatus.Ended))),
            [
                new SpatialVarietyBreakdownResponse(
                    varietyAId,
                    "Variety A",
                    fruitTypeId,
                    "Durian",
                    ActivePlantCount: 4,
                    PercentageOfActivePlants: pctA,
                    OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(null, varietyAId, fruitTypeId))
            ],
            [
                new SpatialFruitTypeBreakdownResponse(
                    fruitTypeId,
                    "Durian",
                    ActivePlantCount: 4,
                    PercentageOfActivePlants: pctA,
                    VarietyCount: 1,
                    OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(null, varietyAId, fruitTypeId))
            ],
            [],
            [],
            TotalZonesInScope: 1,
            TotalRowsInScope: 2,
            TotalVarietiesInScope: 1,
            TotalFruitTypesInScope: 1,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(oracleSummary)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, varietyAId, false),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.PhysicalMetrics.TotalTreePositions, Is.EqualTo(10));
            Assert.That(dto.PhysicalMetrics.PhysicalOccupiedPositions, Is.EqualTo(10));
            Assert.That(dto.PhysicalMetrics.PhysicalEmptyPositions, Is.Zero);
            Assert.That(dto.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(100.00m));
            Assert.That(dto.FilteredPlantMetrics.MatchingActivePlantsCount, Is.EqualTo(4));
            Assert.That(dto.VarietyBreakdown[0].ActivePlantCount, Is.EqualTo(4));
            Assert.That(dto.VarietyBreakdown[0].PercentageOfActivePlants, Is.EqualTo(40.00m));
            Assert.That(dto.FruitTypeBreakdown[0].PercentageOfActivePlants, Is.EqualTo(40.00m));
        });
    }

    [Test]
    public async Task UT_SUM_006_GetSpatialSummary_LifecycleBreakdownAndReplacementHistory_ShouldCountAllFourStates()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        var lifecycleSummary = new OrchardSpatialSummaryResponse(
            orchardId,
            "Lifecycle Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedResponse(null, null, null),
            new SpatialPhysicalMetricsResponse(1, 1, 3, 1, 2, 33.33m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsResponse(
                1,
                new SpatialPlantsLifecycleBreakdownResponse(
                    ActiveCount: 1,
                    DeadCount: 1,
                    RemovedCount: 1,
                    EndedCount: 1,
                    TotalHistoricalPlantsCount: 4,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Ended))),
            [],
            [],
            [],
            [],
            TotalZonesInScope: 1,
            TotalRowsInScope: 1,
            TotalVarietiesInScope: 1,
            TotalFruitTypesInScope: 1,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(lifecycleSummary)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, false),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var breakdown = result.Value.FilteredPlantMetrics.MatchingPlantsLifecycleBreakdown;
        Assert.Multiple(() =>
        {
            Assert.That(breakdown.ActiveCount, Is.EqualTo(1));
            Assert.That(breakdown.DeadCount, Is.EqualTo(1));
            Assert.That(breakdown.RemovedCount, Is.EqualTo(1).And.GreaterThan(0));
            Assert.That(breakdown.EndedCount, Is.EqualTo(1));
            Assert.That(breakdown.TotalHistoricalPlantsCount, Is.EqualTo(4));
            Assert.That(breakdown.DeadPlantsLocateCriteria.LifecycleStatuses, Is.EqualTo(_deadStatuses));
            Assert.That(breakdown.RemovedPlantsLocateCriteria.LifecycleStatuses, Is.EqualTo(_removedStatuses));
            Assert.That(breakdown.EndedPlantsLocateCriteria.LifecycleStatuses, Is.EqualTo(_endedStatuses));
            Assert.That(breakdown.RemovedPlantsLocateCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));
        });
    }

    [Test]
    public async Task UT_SUM_007_GetSpatialSummary_ZeroPhysicalDenominator_ShouldReturnZeroPercentageWithoutDivideByZero()
    {
        Assert.Multiple(() =>
        {
            Assert.That(OrchardSpatialSummaryCalculator.CalculatePercentage(0, 0), Is.EqualTo(0.00m));
            Assert.That(OrchardSpatialSummaryCalculator.CalculatePercentage(3, 0), Is.EqualTo(0.00m));
        });

        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zeroOccSummary = new OrchardSpatialSummaryResponse(
            orchardId,
            "Zero Occupied Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedResponse(null, null, null),
            new SpatialPhysicalMetricsResponse(
                1, 1, 5, 0, 5,
                OrchardSpatialSummaryCalculator.CalculatePercentage(0, 5),
                OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsResponse(
                0,
                new SpatialPlantsLifecycleBreakdownResponse(
                    0, 0, 0, 0, 0,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Ended))),
            [],
            [],
            [],
            [],
            TotalZonesInScope: 1,
            TotalRowsInScope: 1,
            TotalVarietiesInScope: 0,
            TotalFruitTypesInScope: 0,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(zeroOccSummary)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, false),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.PhysicalMetrics.PhysicalOccupiedPositions, Is.Zero);
            Assert.That(result.Value.PhysicalMetrics.PhysicalOccupancyRatePercentage, Is.EqualTo(0.00m));
            Assert.That(result.Value.VarietyBreakdown, Is.Empty);
            Assert.That(result.Value.FruitTypeBreakdown, Is.Empty);
        });
    }

    [Test]
    public void UT_SUM_008_GetSpatialSummary_DisentangledLocateCriteria_ShouldSeparateStructuralFromFilteredPlantCriteria()
    {
        var zoneId = Guid.NewGuid();
        var rowId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();

        var zoneCriteria = OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(zoneId);
        var rowCriteria = OrchardSpatialSummaryCalculator.BuildRowLocateCriteria(zoneId, rowId);
        var emptyPosCriteria = OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(zoneId);
        var varietyCriteria = OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(zoneId, varietyId, fruitTypeId);
        var fruitCriteria = OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(zoneId, varietyId, fruitTypeId);
        var lifecycleCriteria = OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(zoneId, varietyId, PlantLifecycleStatus.Dead, fruitTypeId);

        Assert.Multiple(() =>
        {
            Assert.That(zoneCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(zoneCriteria.RowId, Is.Null);
            Assert.That(zoneCriteria.VarietyId, Is.Null);
            Assert.That(zoneCriteria.FruitTypeId, Is.Null);
            Assert.That(zoneCriteria.IsEmptyPosition, Is.Null);
            Assert.That(zoneCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(zoneCriteria.ObjectTypes, Is.EqualTo(_zoneObjectTypes));

            Assert.That(rowCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(rowCriteria.RowId, Is.EqualTo(rowId));
            Assert.That(rowCriteria.VarietyId, Is.Null);
            Assert.That(rowCriteria.FruitTypeId, Is.Null);
            Assert.That(rowCriteria.IsEmptyPosition, Is.Null);
            Assert.That(rowCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(rowCriteria.ObjectTypes, Is.EqualTo(_rowObjectTypes));

            Assert.That(emptyPosCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(emptyPosCriteria.VarietyId, Is.Null);
            Assert.That(emptyPosCriteria.FruitTypeId, Is.Null);
            Assert.That(emptyPosCriteria.IsEmptyPosition, Is.True);
            Assert.That(emptyPosCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(emptyPosCriteria.ObjectTypes, Is.EqualTo(_positionObjectTypes));

            Assert.That(varietyCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(varietyCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(varietyCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(varietyCriteria.IsEmptyPosition, Is.Null);
            Assert.That(varietyCriteria.LifecycleStatuses, Is.EqualTo(_activeStatuses));
            Assert.That(varietyCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));

            Assert.That(fruitCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(fruitCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(fruitCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(fruitCriteria.LifecycleStatuses, Is.EqualTo(_activeStatuses));
            Assert.That(fruitCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));

            Assert.That(lifecycleCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(lifecycleCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(lifecycleCriteria.FruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(lifecycleCriteria.LifecycleStatuses, Is.EqualTo(_deadStatuses));
            Assert.That(lifecycleCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));
        });
    }

    [Test]
    public async Task UT_SUM_009_GetSpatialSummary_WhenIncludeRowBreakdownFalse_ShouldOmitRowsKeepTotalAndNotFlagTruncated()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        var omittedRowsSummary = new OrchardSpatialSummaryResponse(
            orchardId,
            "Rows Omitted Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedResponse(null, null, null),
            new SpatialPhysicalMetricsResponse(2, 25, 100, 50, 50, 50.00m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsResponse(
                50,
                new SpatialPlantsLifecycleBreakdownResponse(
                    50, 0, 0, 0, 50,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, PlantLifecycleStatus.Ended))),
            [],
            [],
            [],
            RowBreakdown: [],
            TotalZonesInScope: 2,
            TotalRowsInScope: 25,
            TotalVarietiesInScope: 0,
            TotalFruitTypesInScope: 0,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(omittedRowsSummary)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, IncludeRowBreakdown: false),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queries.LastSpatialSummaryIncludeRowBreakdown, Is.False);
            Assert.That(result.Value.RowBreakdown, Is.Empty);
            Assert.That(result.Value.TotalRowsInScope, Is.EqualTo(25));
            Assert.That(result.Value.IsRowBreakdownTruncated, Is.False);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task UT_SUM_010_GetSpatialSummary_ObsoleteKey_ShouldCheckOwnershipBeforeRejecting(bool ownsOrchard)
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardQueries { OrchardBelongsToOwnerResult = ownsOrchard };

        var result = await CreateSummaryHandler(queries, ownerId).Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, false, Guid.NewGuid(), HasObsoleteFruitTypeQuery: true),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(queries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(queries.SpatialSummaryCallCount, Is.Zero);
            Assert.That(result.Error.Code, Is.EqualTo(ownsOrchard
                ? ValidationErrorCodes.ValidationFailed
                : MemberOrchardErrors.NotFound(orchardId).Code));
        });
    }

    [Test]
    public void UT_SUM_011_GetSpatialSummaryValidator_GuidEmptyAllowed_ShouldReachHandler()
    {
        var validator = new GetOrchardSpatialSummaryQueryValidator();

        validator.TestValidate(new GetOrchardSpatialSummaryQuery(Guid.Empty, Guid.Empty, Guid.Empty, false, Guid.Empty))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_SUM_012_GetSpatialSummaryHandler_ShouldForwardExactParametersAndCancellationToken()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();
        var fruitTypeId = Guid.NewGuid();

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(
                OrchardSpatialSummaryCalculator.BuildUnboundedSummary(orchardId, "Delegated Orchard", zoneId, varietyId, fruitTypeId))
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        using var cts = new CancellationTokenSource();
        var token = cts.Token;

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, zoneId, varietyId, IncludeRowBreakdown: true, FruitTypeId: fruitTypeId),
            token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.SpatialSummaryCallCount, Is.EqualTo(1));
            Assert.That(queries.LastSpatialSummaryZoneId, Is.EqualTo(zoneId));
            Assert.That(queries.LastSpatialSummaryVarietyId, Is.EqualTo(varietyId));
            Assert.That(queries.LastSpatialSummaryFruitTypeId, Is.EqualTo(fruitTypeId));
            Assert.That(queries.LastSpatialSummaryIncludeRowBreakdown, Is.True);
            Assert.That(queries.LastSpatialSummaryCancellationToken, Is.EqualTo(token));
        });
    }
}
