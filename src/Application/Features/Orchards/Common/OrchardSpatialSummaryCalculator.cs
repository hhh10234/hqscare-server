using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Orchards.Common;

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

    public static decimal CalculatePercentage(int numerator, int denominator) =>
        denominator <= 0 ? 0m : Math.Round((decimal)numerator * 100m / denominator, 2, MidpointRounding.ToEven);

    public static SpatialLocateCriteriaResponse BuildZoneLocateCriteria(Guid zoneId) =>
        new(zoneId, null, null, null, [], _zoneObjectTypes);

    public static SpatialLocateCriteriaResponse BuildRowLocateCriteria(Guid zoneId, Guid rowId) =>
        new(zoneId, rowId, null, null, [], _rowObjectTypes);

    public static SpatialLocateCriteriaResponse BuildEmptyPositionsLocateCriteria(Guid? filterZoneId) =>
        new(filterZoneId, null, null, true, [], _positionObjectTypes);

    public static SpatialLocateCriteriaResponse BuildVarietyLocateCriteria(
        Guid? filterZoneId,
        Guid varietyId,
        Guid? fruitTypeId = null) =>
        new(filterZoneId, null, varietyId, null, _activeLifecycleStatuses, _plantObjectTypes, fruitTypeId);

    public static SpatialLocateCriteriaResponse BuildFruitTypeLocateCriteria(
        Guid? filterZoneId,
        Guid? filterVarietyId,
        Guid? fruitTypeId = null) =>
        new(filterZoneId, null, filterVarietyId, null, _activeLifecycleStatuses, _plantObjectTypes, fruitTypeId);

    public static SpatialLocateCriteriaResponse BuildLifecyclePlantLocateCriteria(
        Guid? filterZoneId,
        Guid? filterVarietyId,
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

        return new SpatialLocateCriteriaResponse(
            filterZoneId,
            null,
            filterVarietyId,
            null,
            statuses,
            _plantObjectTypes,
            fruitTypeId);
    }

    public static OrchardSpatialSummaryResponse BuildUnboundedSummary(
        Guid orchardId,
        string orchardName,
        Guid? zoneId,
        Guid? varietyId,
        Guid? fruitTypeId = null)
    {
        return new OrchardSpatialSummaryResponse(
            OrchardId: orchardId,
            OrchardName: orchardName,
            HasBoundary: false,
            HasSpatialData: false,
            FilterApplied: new SpatialFilterAppliedResponse(zoneId, varietyId, fruitTypeId),
            PhysicalMetrics: new SpatialPhysicalMetricsResponse(
                TotalZones: 0,
                TotalPlantingRows: 0,
                TotalTreePositions: 0,
                PhysicalOccupiedPositions: 0,
                PhysicalEmptyPositions: 0,
                PhysicalOccupancyRatePercentage: 0m,
                EmptyPositionsLocateCriteria: BuildEmptyPositionsLocateCriteria(zoneId)),
            FilteredPlantMetrics: new SpatialFilteredPlantMetricsResponse(
                MatchingActivePlantsCount: 0,
                MatchingPlantsLifecycleBreakdown: new SpatialPlantsLifecycleBreakdownResponse(
                    ActiveCount: 0,
                    DeadCount: 0,
                    RemovedCount: 0,
                    EndedCount: 0,
                    TotalHistoricalPlantsCount: 0,
                    DeadPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, PlantLifecycleStatus.Dead, fruitTypeId),
                    RemovedPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, PlantLifecycleStatus.Removed, fruitTypeId),
                    EndedPlantsLocateCriteria: BuildLifecyclePlantLocateCriteria(zoneId, varietyId, PlantLifecycleStatus.Ended, fruitTypeId))),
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
