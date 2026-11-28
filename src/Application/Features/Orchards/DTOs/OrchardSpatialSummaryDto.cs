using System.Text.Json.Serialization;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record OrchardSpatialSummaryDto(
    Guid OrchardId,
    string OrchardName,
    bool HasBoundary,
    bool HasSpatialData,
    SpatialFilterAppliedDto FilterApplied,
    SpatialPhysicalMetricsDto PhysicalMetrics,
    SpatialFilteredPlantMetricsDto FilteredPlantMetrics,
    IReadOnlyList<SpatialVarietyBreakdownDto> VarietyBreakdown,
    IReadOnlyList<SpatialFruitTypeBreakdownDto> FruitTypeBreakdown,
    IReadOnlyList<SpatialZoneBreakdownDto> ZoneBreakdown,
    IReadOnlyList<SpatialRowBreakdownDto> RowBreakdown,
    int TotalZonesInScope,
    int TotalRowsInScope,
    int TotalVarietiesInScope,
    int TotalFruitTypesInScope,
    bool IsZoneBreakdownTruncated,
    bool IsRowBreakdownTruncated,
    bool IsVarietyBreakdownTruncated,
    bool IsFruitTypeBreakdownTruncated);

public sealed record SpatialFilterAppliedDto(
    Guid? ZoneId,
    Guid? VarietyId,
    string? FruitType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FruitTypeId = null);

public sealed record SpatialLocateCriteriaDto(
    Guid? ZoneId,
    Guid? RowId,
    Guid? VarietyId,
    string? FruitType,
    bool? IsEmptyPosition,
    IReadOnlyList<PlantLifecycleStatus> LifecycleStatuses,
    IReadOnlyList<OrchardObjectType> ObjectTypes,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? FruitTypeId = null);

public sealed record SpatialPhysicalMetricsDto(
    int TotalZones,
    int TotalPlantingRows,
    int TotalTreePositions,
    int PhysicalOccupiedPositions,
    int PhysicalEmptyPositions,
    decimal PhysicalOccupancyRatePercentage,
    SpatialLocateCriteriaDto EmptyPositionsLocateCriteria);

public sealed record SpatialFilteredPlantMetricsDto(
    int MatchingActivePlantsCount,
    SpatialPlantsLifecycleBreakdownDto MatchingPlantsLifecycleBreakdown);

public sealed record SpatialPlantsLifecycleBreakdownDto(
    int ActiveCount,
    int DeadCount,
    int RemovedCount,
    int EndedCount,
    int TotalHistoricalPlantsCount,
    SpatialLocateCriteriaDto DeadPlantsLocateCriteria,
    SpatialLocateCriteriaDto RemovedPlantsLocateCriteria,
    SpatialLocateCriteriaDto EndedPlantsLocateCriteria);

public sealed record SpatialVarietyBreakdownDto(
    Guid VarietyId,
    string VarietyCode,
    string VarietyName,
    string FruitTypeCode,
    string FruitTypeName,
    int ActivePlantCount,
    decimal PercentageOfActivePlants,
    SpatialLocateCriteriaDto LocateCriteria);

public sealed record SpatialFruitTypeBreakdownDto(
    string FruitTypeCode,
    string FruitTypeName,
    int ActivePlantCount,
    decimal PercentageOfActivePlants,
    int VarietyCount,
    SpatialLocateCriteriaDto LocateCriteria);

public sealed record SpatialZoneBreakdownDto(
    Guid ZoneId,
    string ZoneCode,
    string ZoneName,
    int RowCount,
    int TotalPositions,
    int OccupiedPositions,
    int EmptyPositions,
    int ActivePlantCount,
    SpatialLocateCriteriaDto LocateCriteria);

public sealed record SpatialRowBreakdownDto(
    Guid RowId,
    Guid ZoneId,
    string ZoneCode,
    string RowCode,
    string RowName,
    int TotalPositions,
    int OccupiedPositions,
    int EmptyPositions,
    int ActivePlantCount,
    SpatialLocateCriteriaDto LocateCriteria);
