using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreateZone;

public sealed record CreateZoneCommand(
    Guid OrchardId,
    string ZoneName,
    GeoJsonPolygon ZonePolygon) : ICommand<Result<ZoneResponse>>, ISpatialCommand;
