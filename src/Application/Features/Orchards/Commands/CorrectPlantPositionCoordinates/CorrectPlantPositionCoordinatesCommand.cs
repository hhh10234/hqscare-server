using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;

public sealed record CorrectPlantPositionCoordinatesCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    Guid PositionId,
    PositionCoordinates Coordinates,
    string RowVersion) : ICommand<Result<PlantPositionResponse>>, ISpatialCommand;
