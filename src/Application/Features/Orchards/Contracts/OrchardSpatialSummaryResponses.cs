using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record OrchardSpatialSummaryResponse(
    Guid OrchardId,
    string OrchardName,
    bool HasBoundary,
    bool HasSpatialData,
    SpatialFilterAppliedResponse FilterApplied,
    SpatialPhysicalMetricsResponse PhysicalMetrics,
    SpatialFilteredPlantMetricsResponse FilteredPlantMetrics,
    IReadOnlyList<SpatialVarietyBreakdownResponse> VarietyBreakdown,
    IReadOnlyList<SpatialFruitTypeBreakdownResponse> FruitTypeBreakdown,
    IReadOnlyList<SpatialZoneBreakdownResponse> ZoneBreakdown,
    IReadOnlyList<SpatialRowBreakdownResponse> RowBreakdown,
    int TotalZonesInScope,
    int TotalRowsInScope,
    int TotalVarietiesInScope,
    int TotalFruitTypesInScope,
    bool IsZoneBreakdownTruncated,
    bool IsRowBreakdownTruncated,
    bool IsVarietyBreakdownTruncated,
    bool IsFruitTypeBreakdownTruncated);

public sealed record SpatialFilterAppliedResponse(
    Guid? ZoneId,
    Guid? VarietyId,
    Guid? FruitTypeId = null);

public sealed record SpatialLocateCriteriaResponse(
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    bool? IsEmptyPosition,
    IReadOnlyList<PlantLifecycleStatus> LifecycleStatuses,
    IReadOnlyList<OrchardObjectType> ObjectTypes,
    Guid? FruitTypeId = null);

public sealed record SpatialPhysicalMetricsResponse(
    int TotalZones,
    int TotalPlantingRows,
    int TotalTreePositions,
    int PhysicalOccupiedPositions,
    int PhysicalEmptyPositions,
    decimal PhysicalOccupancyRatePercentage,
    SpatialLocateCriteriaResponse EmptyPositionsLocateCriteria);

public sealed record SpatialFilteredPlantMetricsResponse(
    int MatchingActivePlantsCount,
    SpatialPlantsLifecycleBreakdownResponse MatchingPlantsLifecycleBreakdown);

public sealed record SpatialPlantsLifecycleBreakdownResponse(
    int ActiveCount,
    int DeadCount,
    int RemovedCount,
    int EndedCount,
    int TotalHistoricalPlantsCount,
    SpatialLocateCriteriaResponse DeadPlantsLocateCriteria,
    SpatialLocateCriteriaResponse RemovedPlantsLocateCriteria,
    SpatialLocateCriteriaResponse EndedPlantsLocateCriteria);

public sealed record SpatialVarietyBreakdownResponse(
    Guid VarietyId,
    string VarietyName,
    Guid FruitTypeId,
    string FruitTypeName,
    int ActivePlantCount,
    decimal PercentageOfActivePlants,
    SpatialLocateCriteriaResponse LocateCriteria);

public sealed record SpatialFruitTypeBreakdownResponse(
    Guid FruitTypeId,
    string FruitTypeName,
    int ActivePlantCount,
    decimal PercentageOfActivePlants,
    int VarietyCount,
    SpatialLocateCriteriaResponse LocateCriteria);

public sealed record SpatialZoneBreakdownResponse(
    Guid ZoneId,
    string ZoneName,
    int RowCount,
    int TotalPositions,
    int OccupiedPositions,
    int EmptyPositions,
    int ActivePlantCount,
    SpatialLocateCriteriaResponse LocateCriteria);

public sealed record SpatialRowBreakdownResponse(
    Guid RowId,
    Guid ZoneId,
    string ZoneName,
    string RowName,
    int TotalPositions,
    int OccupiedPositions,
    int EmptyPositions,
    int ActivePlantCount,
    SpatialLocateCriteriaResponse LocateCriteria);
