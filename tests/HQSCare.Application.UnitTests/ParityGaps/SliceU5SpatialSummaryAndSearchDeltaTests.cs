using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.OrchardMap.Queries.SearchOrchardObjects;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;
using MapGeoJsonPolygonDto = HQSCare.Application.Features.OrchardMap.DTOs.GeoJsonPolygonDto;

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
    public void UT_SRC_017_SearchOrchardObjectsValidator_IsEmptyPositionAndFruitTypeBounds_ShouldValidate()
    {
        var validator = new SearchOrchardObjectsQueryValidator();

        var emptyPosTrue = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: true));
        emptyPosTrue.ShouldNotHaveAnyValidationErrors();

        var emptyPosFalse = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: false));
        emptyPosFalse.ShouldNotHaveAnyValidationErrors();

        var fruitValid = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: "DURIAN"));
        fruitValid.ShouldNotHaveAnyValidationErrors();

        var fruitBlankOnly = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: "   "));
        fruitBlankOnly.ShouldHaveValidationErrorFor(q => q.SearchTerm)
            .WithErrorCode(OrchardMapValidationCodes.SearchTermRequired);

        var fruit50 = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: new string('A', 50)));
        fruit50.ShouldNotHaveAnyValidationErrors();

        var fruit50Padded = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: $"  {new string('A', 50)}  "));
        fruit50Padded.ShouldNotHaveAnyValidationErrors();

        var fruit51 = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: new string('A', 51)));
        fruit51.ShouldHaveValidationErrorFor(q => q.FruitType)
            .WithErrorCode(OrchardMapValidationCodes.FruitTypeTooLong);

        var combined = validator.TestValidate(new SearchOrchardObjectsQuery(null, null, null, Guid.NewGuid(), null, null, IsEmptyPosition: true));
        combined.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public async Task UT_SRC_018_SearchOrchardObjectsHandler_IsEmptyPositionAndFruitTypeNormalization_ShouldForwardNormalizedCriteria()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var queries = new FakeOrchardMapQueries();
        queries.OrchardsByOwnerId[ownerId] =
            new OrchardMapHeaderDto(orchardId, "ORC-01", "Orchard Alpha", OrchardStatus.Active, _mapBoundaryDto);

        var handler = CreateSearchHandler(queries, ownerId);

        var emptyPosResult = await handler.Handle(
            new SearchOrchardObjectsQuery(null, null, null, null, null, null, IsEmptyPosition: true),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(emptyPosResult.IsSuccess, Is.True);
            Assert.That(queries.LastSearchOrchardId, Is.EqualTo(orchardId));
            Assert.That(queries.LastSearchCriteria?.IsEmptyPosition, Is.True);
            Assert.That(queries.LastSearchCriteria?.FruitType, Is.Null);
        });

        var fruitTrimResult = await handler.Handle(
            new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: " durian "),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(fruitTrimResult.IsSuccess, Is.True);
            Assert.That(queries.LastSearchCriteria?.FruitType, Is.EqualTo("DURIAN"));
            Assert.That(queries.LastSearchCriteria?.IsEmptyPosition, Is.Null);
        });

        var unknownFruitResult = await handler.Handle(
            new SearchOrchardObjectsQuery(null, null, null, null, null, null, FruitType: "UNKNOWN_CODE"),
            CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(unknownFruitResult.IsSuccess, Is.True);
            Assert.That(queries.LastSearchCriteria?.FruitType, Is.EqualTo("UNKNOWN_CODE"));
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, null, false),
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
            new GetOrchardSpatialSummaryQuery(foreignOrchardId, null, null, null, false),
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

        var unbounded = OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
            orchardId,
            "Unbounded Orchard",
            zoneId,
            varietyId,
            "MANGO");

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(unbounded)
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, zoneId, varietyId, " mango ", false),
            CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        var dto = result.Value;
        Assert.Multiple(() =>
        {
            Assert.That(dto.HasBoundary, Is.False);
            Assert.That(dto.HasSpatialData, Is.False);
            Assert.That(dto.FilterApplied.ZoneId, Is.EqualTo(zoneId));
            Assert.That(dto.FilterApplied.VarietyId, Is.EqualTo(varietyId));
            Assert.That(dto.FilterApplied.FruitType, Is.EqualTo("MANGO"));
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

        var summary = new OrchardSpatialSummaryDto(
            orchardId,
            "Tier 3 Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedDto(null, null, null),
            new SpatialPhysicalMetricsDto(2, 0, 0, 0, 0, 0m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsDto(
                0,
                new SpatialPlantsLifecycleBreakdownDto(
                    0, 0, 0, 0, 0,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Ended))),
            [],
            [],
            [
                new SpatialZoneBreakdownDto(z1, "ZN-01", "Zone 1", 0, 0, 0, 0, 0, OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z1)),
                new SpatialZoneBreakdownDto(z2, "ZN-02", "Zone 2", 0, 0, 0, 0, 0, OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z2))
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, null, false),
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
        var pctA = OrchardSpatialSummaryCalculator.CalculatePercentage(4, 10);
        var occRate = OrchardSpatialSummaryCalculator.CalculatePercentage(10, 10);

        var oracleSummary = new OrchardSpatialSummaryDto(
            orchardId,
            "Oracle Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedDto(null, varietyAId, null),
            new SpatialPhysicalMetricsDto(1, 2, 10, 10, 0, occRate, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsDto(
                4,
                new SpatialPlantsLifecycleBreakdownDto(
                    4, 0, 0, 0, 4,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, varietyAId, null, PlantLifecycleStatus.Ended))),
            [
                new SpatialVarietyBreakdownDto(
                    varietyAId,
                    "VR-A",
                    "Variety A",
                    "DURIAN",
                    "Durian",
                    ActivePlantCount: 4,
                    PercentageOfActivePlants: pctA,
                    OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(null, varietyAId, "DURIAN"))
            ],
            [
                new SpatialFruitTypeBreakdownDto(
                    "DURIAN",
                    "Durian",
                    ActivePlantCount: 4,
                    PercentageOfActivePlants: pctA,
                    VarietyCount: 1,
                    OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(null, varietyAId, "DURIAN"))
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, varietyAId, null, false),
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

        var lifecycleSummary = new OrchardSpatialSummaryDto(
            orchardId,
            "Lifecycle Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedDto(null, null, null),
            new SpatialPhysicalMetricsDto(1, 1, 3, 1, 2, 33.33m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsDto(
                1,
                new SpatialPlantsLifecycleBreakdownDto(
                    ActiveCount: 1,
                    DeadCount: 1,
                    RemovedCount: 1,
                    EndedCount: 1,
                    TotalHistoricalPlantsCount: 4,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Ended))),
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, null, false),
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
        var zeroOccSummary = new OrchardSpatialSummaryDto(
            orchardId,
            "Zero Occupied Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedDto(null, null, null),
            new SpatialPhysicalMetricsDto(
                1, 1, 5, 0, 5,
                OrchardSpatialSummaryCalculator.CalculatePercentage(0, 5),
                OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsDto(
                0,
                new SpatialPlantsLifecycleBreakdownDto(
                    0, 0, 0, 0, 0,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Ended))),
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, null, false),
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

        var zoneCriteria = OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(zoneId);
        var rowCriteria = OrchardSpatialSummaryCalculator.BuildRowLocateCriteria(zoneId, rowId);
        var emptyPosCriteria = OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(zoneId);
        var varietyCriteria = OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(zoneId, varietyId, "DURIAN");
        var fruitCriteria = OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(zoneId, varietyId, "DURIAN");
        var lifecycleCriteria = OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(zoneId, varietyId, "DURIAN", PlantLifecycleStatus.Dead);

        Assert.Multiple(() =>
        {
            Assert.That(zoneCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(zoneCriteria.RowId, Is.Null);
            Assert.That(zoneCriteria.VarietyId, Is.Null);
            Assert.That(zoneCriteria.FruitType, Is.Null);
            Assert.That(zoneCriteria.IsEmptyPosition, Is.Null);
            Assert.That(zoneCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(zoneCriteria.ObjectTypes, Is.EqualTo(_zoneObjectTypes));

            Assert.That(rowCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(rowCriteria.RowId, Is.EqualTo(rowId));
            Assert.That(rowCriteria.VarietyId, Is.Null);
            Assert.That(rowCriteria.FruitType, Is.Null);
            Assert.That(rowCriteria.IsEmptyPosition, Is.Null);
            Assert.That(rowCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(rowCriteria.ObjectTypes, Is.EqualTo(_rowObjectTypes));

            Assert.That(emptyPosCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(emptyPosCriteria.VarietyId, Is.Null);
            Assert.That(emptyPosCriteria.FruitType, Is.Null);
            Assert.That(emptyPosCriteria.IsEmptyPosition, Is.True);
            Assert.That(emptyPosCriteria.LifecycleStatuses, Is.Empty);
            Assert.That(emptyPosCriteria.ObjectTypes, Is.EqualTo(_positionObjectTypes));

            Assert.That(varietyCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(varietyCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(varietyCriteria.FruitType, Is.EqualTo("DURIAN"));
            Assert.That(varietyCriteria.IsEmptyPosition, Is.Null);
            Assert.That(varietyCriteria.LifecycleStatuses, Is.EqualTo(_activeStatuses));
            Assert.That(varietyCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));

            Assert.That(fruitCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(fruitCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(fruitCriteria.FruitType, Is.EqualTo("DURIAN"));
            Assert.That(fruitCriteria.LifecycleStatuses, Is.EqualTo(_activeStatuses));
            Assert.That(fruitCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));

            Assert.That(lifecycleCriteria.ZoneId, Is.EqualTo(zoneId));
            Assert.That(lifecycleCriteria.VarietyId, Is.EqualTo(varietyId));
            Assert.That(lifecycleCriteria.FruitType, Is.EqualTo("DURIAN"));
            Assert.That(lifecycleCriteria.LifecycleStatuses, Is.EqualTo(_deadStatuses));
            Assert.That(lifecycleCriteria.ObjectTypes, Is.EqualTo(_plantObjectTypes));
        });
    }

    [Test]
    public async Task UT_SUM_009_GetSpatialSummary_WhenIncludeRowBreakdownFalse_ShouldOmitRowsKeepTotalAndNotFlagTruncated()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        var omittedRowsSummary = new OrchardSpatialSummaryDto(
            orchardId,
            "Rows Omitted Orchard",
            HasBoundary: true,
            HasSpatialData: true,
            new SpatialFilterAppliedDto(null, null, null),
            new SpatialPhysicalMetricsDto(2, 25, 100, 50, 50, 50.00m, OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(null)),
            new SpatialFilteredPlantMetricsDto(
                50,
                new SpatialPlantsLifecycleBreakdownDto(
                    50, 0, 0, 0, 50,
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Dead),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Removed),
                    OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(null, null, null, PlantLifecycleStatus.Ended))),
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
            new GetOrchardSpatialSummaryQuery(orchardId, null, null, null, IncludeRowBreakdown: false),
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

    [Test]
    public void UT_SUM_010_GetSpatialSummary_FruitTypeNormalization_ShouldTrimUppercaseAndNullBlank()
    {
        Assert.Multiple(() =>
        {
            Assert.That(OrchardSpatialSummaryCalculator.NormalizeFruitType(" durian "), Is.EqualTo("DURIAN"));
            Assert.That(OrchardSpatialSummaryCalculator.NormalizeFruitType("   "), Is.Null);
            Assert.That(OrchardSpatialSummaryCalculator.NormalizeFruitType(string.Empty), Is.Null);
            Assert.That(OrchardSpatialSummaryCalculator.NormalizeFruitType(null), Is.Null);
        });
    }

    [Test]
    public void UT_SUM_011_GetSpatialSummaryValidator_GuidEmptyAllowedAndFruitTypeMax50Bounds_ShouldValidate()
    {
        var validator = new GetOrchardSpatialSummaryQueryValidator();

        var emptyGuidsResult = validator.TestValidate(
            new GetOrchardSpatialSummaryQuery(Guid.Empty, Guid.Empty, Guid.Empty, null, false));
        emptyGuidsResult.ShouldNotHaveAnyValidationErrors();

        var blankFruitResult = validator.TestValidate(
            new GetOrchardSpatialSummaryQuery(Guid.NewGuid(), null, null, "   ", false));
        blankFruitResult.ShouldNotHaveAnyValidationErrors();

        var exact50Result = validator.TestValidate(
            new GetOrchardSpatialSummaryQuery(Guid.NewGuid(), null, null, new string('A', 50), false));
        exact50Result.ShouldNotHaveAnyValidationErrors();

        var padded50Result = validator.TestValidate(
            new GetOrchardSpatialSummaryQuery(Guid.NewGuid(), null, null, $"  {new string('A', 50)}  ", false));
        padded50Result.ShouldNotHaveAnyValidationErrors();

        var over51Result = validator.TestValidate(
            new GetOrchardSpatialSummaryQuery(Guid.NewGuid(), null, null, new string('A', 51), false));
        over51Result.ShouldHaveValidationErrorFor(q => q.FruitType)
            .WithErrorCode(OrchardValidationCodes.FruitTypeTooLong);
    }

    [Test]
    public async Task UT_SUM_012_GetSpatialSummaryHandler_ShouldForwardExactParametersAndCancellationToken()
    {
        var ownerId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var queries = new FakeOrchardQueries
        {
            OrchardBelongsToOwnerResult = true,
            SpatialSummaryResponse = Result.Success(
                OrchardSpatialSummaryCalculator.BuildUnboundedSummary(orchardId, "Delegated Orchard", zoneId, varietyId, "DURIAN"))
        };
        var handler = CreateSummaryHandler(queries, ownerId);

        using var cts = new CancellationTokenSource();
        var token = cts.Token;

        var result = await handler.Handle(
            new GetOrchardSpatialSummaryQuery(orchardId, zoneId, varietyId, "  durian  ", IncludeRowBreakdown: true),
            token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(queries.OwnershipCheckCount, Is.EqualTo(1));
            Assert.That(queries.LastOwnershipCheckOwnerId, Is.EqualTo(ownerId));
            Assert.That(queries.SpatialSummaryCallCount, Is.EqualTo(1));
            Assert.That(queries.LastSpatialSummaryZoneId, Is.EqualTo(zoneId));
            Assert.That(queries.LastSpatialSummaryVarietyId, Is.EqualTo(varietyId));
            Assert.That(queries.LastSpatialSummaryFruitType, Is.EqualTo("DURIAN"));
            Assert.That(queries.LastSpatialSummaryIncludeRowBreakdown, Is.True);
            Assert.That(queries.LastSpatialSummaryCancellationToken, Is.EqualTo(token));
        });
    }
}
