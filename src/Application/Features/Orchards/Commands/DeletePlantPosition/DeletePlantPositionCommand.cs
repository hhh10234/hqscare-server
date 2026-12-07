using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.DeletePlantPosition;

public sealed record DeletePlantPositionCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    Guid PositionId,
    string RowVersion) : ICommand<Result<DeletePlantPositionResponseDto>>, ISpatialCommand;
