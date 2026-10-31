namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record MapRowDto(
    Guid Id,
    Guid ZoneId,
    string RowCode,
    string RowName,
    GeoJsonLineStringDto Line,
    int CareAttentionCount,
    int UnresolvedFindingCount);

