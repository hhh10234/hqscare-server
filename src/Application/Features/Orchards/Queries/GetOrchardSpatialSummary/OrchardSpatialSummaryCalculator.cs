using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;

public static class OrchardSpatialSummaryCalculator
{
    private static readonly OrchardObjectType[] _zoneObjectTypes = [OrchardObjectType.Zone];
    private static readonly OrchardObjectType[] _rowObjectTypes = [OrchardObjectType.Row];
    private static readonly OrchardObjectType[] _positionObjectTypes = [OrchardObjectType.Position];
    private static readonly OrchardObjectType[] _plantObjectTypes = [OrchardObjectType.Plant];
    private static readonly PlantLifecycleStatus[] _activeLifecycleStatuses = [PlantLifecycleStatus.Active];
    private static readonly PlantLifecycleStatus[] _deadLifecycleStatuses = [PlantLifecycleStatus.Dead];
    private static readonly PlantLifecycleStatus[] _removedLifecycleStatuses = [PlantLifecycleStatus.Removed];
    private static readonly PlantLifecycleStatus[] _endedLifecycleStatuses = [PlantLifecycleStatus.Ended];

    public static string? NormalizeFruitType(string? fruitType) =>
        string.IsNullOrWhiteSpace(fruitType) ? null : fruitType.Trim().ToUpperInvariant();

    public static decimal CalculatePercentage(int numerator, int denominator) =>
        denominator <= 0 ? 0m : Math.Round((decimal)numerator * 100m / denominator, 2, MidpointRounding.ToEven);

    public static SpatialLocateCriteriaDto BuildZoneLocateCriteria(Guid zoneId) =>
        new(zoneId, null, null, null, null, [], _zoneObjectTypes);

    public static SpatialLocateCriteriaDto BuildRowLocateCriteria(Guid zoneId, Guid rowId) =>
        new(zoneId, rowId, null, null, null, [], _rowObjectTypes);

    public static SpatialLocateCriteriaDto BuildEmptyPositionsLocateCriteria(Guid? filterZoneId) =>
        new(filterZoneId, null, null, null, true, [], _positionObjectTypes);

    public static SpatialLocateCriteriaDto BuildVarietyLocateCriteria(
        Guid? filterZoneId,
        Guid varietyId,
        string? fruitTypeCode,
        Guid? fruitTypeId = null) =>
        new(filterZoneId, null, varietyId, fruitTypeCode, null, _activeLifecycleStatuses, _plantObjectTypes, fruitTypeId);

    public static SpatialLocateCriteriaDto BuildFruitTypeLocateCriteria(
        Guid? filterZoneId,
        Guid? filterVarietyId,
        string? fruitTypeCode,
        Guid? fruitTypeId = null) =>
        new(filterZoneId, null, filterVarietyId, fruitTypeCode, null, _activeLifecycleStatuses, _plantObjectTypes, fruitTypeId);

    public static SpatialLocateCriteriaDto BuildLifecyclePlantLocateCriteria(
        Guid? filterZoneId,
        Guid? filterVarietyId,
        string? normalizedFruitType,
        PlantLifecycleStatus status,
        Guid? fruitTypeId = null)
    {
        IReadOnlyList<PlantLifecycleStatus> statuses = status switch
        {
            PlantLifecycleStatus.Active => _activeLifecycleStatuses,
            PlantLifecycleStatus.Dead => _deadLifecycleStatuses,
            PlantLifecycleStatus.Removed => _removedLifecycleStatuses,
            PlantLifecycleStatus.Ended => _endedLifecycleStatuses,
            _ => [status]
        };

        return new SpatialLocateCriteriaDto(
            filterZoneId,
            null,
            filterVarietyId,
            normalizedFruitType,
            null,
            statuses,
            _plantObjectTypes,
            fruitTypeId);
    }

    public static OrchardSpatialSummaryDto BuildUnboundedSummary(
        Guid orchardId,
        string orchardName,
        Guid? zoneId,
        Guid? varietyId,
        string? normalizedFruitType,
        Guid? fruitTypeId = null)
    {
        return new OrchardSpatialSummaryDto(
            OrchardId: orchardId,
            OrchardName: orchardName,
            HasBoundary: false,
            HasSpatialData: false,
            FilterApplied: new SpatialFilterAppliedDto(zoneId, varietyId, normalizedFruitType, fruitTypeId),
            PhysicalMetrics: new SpatialPhysicalMetricsDto(
                TotalZones: 0,
                TotalPlantingRows: 0,
                TotalTreePositions: 0,
                PhysicalOccupiedPositions: 0,
                PhysicalEmptyPositions: 0,
                PhysicalOccupancyRatePercentage: 0m,
                EmptyPositionsLocateCriteria: BuildEmptyPositionsLocateCriteria(zoneId)),
            FilteredPlantMetrics: new SpatialFilteredPlantMetricsDto(
                MatchingActivePlantsCount: 0,
                MatchingPlantsLifecycleBreakdown: new SpatialPlantsLifecycleBreakdownDto(
                    ActiveCount: 0,
                    DeadCount: 0,
                    RemovedCount: 0,
                    EndedCount: 0,
                    TotalHistoricalPlantsCount: 0,
                    DeadPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Dead, fruitTypeId),
                    RemovedPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Removed, fruitTypeId),
                    EndedPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Ended, fruitTypeId))),
            VarietyBreakdown: [],
            FruitTypeBreakdown: [],
            ZoneBreakdown: [],
            RowBreakdown: [],
            TotalZonesInScope: 0,
            TotalRowsInScope: 0,
            TotalVarietiesInScope: 0,
            TotalFruitTypesInScope: 0,
            IsZoneBreakdownTruncated: false,
            IsRowBreakdownTruncated: false,
            IsVarietyBreakdownTruncated: false,
            IsFruitTypeBreakdownTruncated: false);
    }
}
