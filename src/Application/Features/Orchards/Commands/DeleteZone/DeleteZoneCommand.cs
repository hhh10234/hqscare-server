using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteZone;

public sealed record DeleteZoneCommand(
    Guid OrchardId,
    Guid ZoneId,
    string RowVersion) : ICommand<Result>, ISpatialCommand;
