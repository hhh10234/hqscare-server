using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record OrchardMapHeaderDto(
    Guid OrchardId,
    string OrchardName,
    OrchardStatus Status,
    GeoJsonPolygonDto? Boundary);

