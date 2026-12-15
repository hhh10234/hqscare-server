using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.Contracts;

public sealed record GeoJsonLineString(string Type, IReadOnlyList<IReadOnlyList<double>> Coordinates);

public sealed record GeoJsonPoint(string Type, IReadOnlyList<double> Coordinates);

public sealed record GeoJsonPolygon(string Type, IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> Coordinates);

public sealed record MapPlantResponse(
    Guid Id,
    Guid VarietyId,
    string VarietyName,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly PlantingDate);

public sealed record MapPositionResponse(
    Guid Id,
    Guid RowId,
    int PositionCode,
    GeoJsonPoint Location,
    MapPlantResponse? CurrentPlant,
    int CareAttentionCount,
    int UnresolvedFindingCount);

public sealed record MapRowResponse(
    Guid Id,
    Guid ZoneId,
    string RowName,
    GeoJsonLineString Line,
    int CareAttentionCount,
    int UnresolvedFindingCount);

public sealed record MapSearchItemsResponse(
    IReadOnlyList<MapSearchZoneResponse> Zones,
    IReadOnlyList<MapSearchRowResponse> Rows,
    IReadOnlyList<MapSearchPositionResponse> Positions,
    IReadOnlyList<MapSearchPlantResponse> Plants,
    IReadOnlyList<OrchardObjectType> TruncatedTypes);

public sealed record MapSearchPlantResponse(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    Guid RowId,
    string RowName,
    Guid PositionId,
    int PositionCode,
    Guid VarietyId,
    string VarietyName,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly PlantingDate,
    DateOnly StatusEffectiveDate,
    GeoJsonPoint Location);

public sealed record MapSearchPositionResponse(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    Guid RowId,
    string RowName,
    int PositionCode,
    GeoJsonPoint Location,
    MapPlantResponse? CurrentPlant);

public sealed record MapSearchResultResponse(
    bool HasBoundary,
    IReadOnlyList<MapSearchZoneResponse> Zones,
    IReadOnlyList<MapSearchRowResponse> Rows,
    IReadOnlyList<MapSearchPositionResponse> Positions,
    IReadOnlyList<MapSearchPlantResponse> Plants,
    IReadOnlyList<OrchardObjectType> TruncatedTypes);

public sealed record MapSearchRowResponse(
    Guid Id,
    Guid ZoneId,
    string ZoneName,
    string RowName,
    GeoJsonLineString Line);

public sealed record MapSearchZoneResponse(
    Guid Id,
    string ZoneName,
    GeoJsonPolygon Polygon);

public sealed record MapZoneResponse(
    Guid Id,
    string ZoneName,
    GeoJsonPolygon Polygon,
    int CareAttentionCount,
    int UnresolvedFindingCount);

public sealed record OrchardMapResponse(
    Guid OrchardId,
    string OrchardName,
    OrchardStatus Status,
    bool HasBoundary,
    GeoJsonPolygon? Boundary,
    IReadOnlyList<MapZoneResponse> Zones,
    IReadOnlyList<MapRowResponse> Rows,
    IReadOnlyList<MapPositionResponse> Positions,
    IReadOnlyList<OrchardMapLayer> TruncatedLayers);

public sealed record OrchardMapHeaderResponse(
    Guid OrchardId,
    string OrchardName,
    OrchardStatus Status,
    GeoJsonPolygon? Boundary);

public sealed record OrchardMapLayersResponse(
    IReadOnlyList<MapZoneResponse> Zones,
    IReadOnlyList<MapRowResponse> Rows,
    IReadOnlyList<MapPositionResponse> Positions,
    IReadOnlyList<OrchardMapLayer> TruncatedLayers);
