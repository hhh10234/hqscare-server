namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapPositionDto(
    Guid Id,
    Guid RowId,
    int PositionCode,
    GeoJsonPointDto Location,
    MapPlantDto? CurrentPlant,
    int CareAttentionCount,
    int UnresolvedFindingCount);

