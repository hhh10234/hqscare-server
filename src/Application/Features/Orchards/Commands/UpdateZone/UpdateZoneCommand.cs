using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateZone;

public sealed record UpdateZoneCommand(
    Guid OrchardId,
    Guid ZoneId,
    string ZoneName,
    GeoJsonPolygon ZonePolygon,
    string RowVersion) : ICommand<Result<ZoneResponse>>, ISpatialCommand;
