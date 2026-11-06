using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreateZone;

public sealed record CreateZoneCommand(
    Guid OrchardId,
    string? ZoneCode,
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon) : ICommand<Result<ZoneDto>>, ISpatialCommand;
