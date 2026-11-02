using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateZone;

public sealed record UpdateZoneCommand(
    Guid OrchardId,
    Guid ZoneId,
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon,
    string RowVersion) : ICommand<Result<ZoneDto>>, ISpatialCommand;
