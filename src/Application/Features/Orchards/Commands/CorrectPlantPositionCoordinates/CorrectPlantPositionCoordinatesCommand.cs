using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;

public sealed record CorrectPlantPositionCoordinatesCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    Guid PositionId,
    PositionCoordinatesDto Coordinates,
    string RowVersion) : ICommand<Result<PlantPositionResponse>>, ISpatialCommand;
