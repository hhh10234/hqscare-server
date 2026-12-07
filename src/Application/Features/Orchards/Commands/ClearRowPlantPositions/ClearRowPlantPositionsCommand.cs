using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;

public sealed record ClearRowPlantPositionsCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string RowVersion) : ICommand<Result<ClearRowPositionsResponseDto>>, ISpatialCommand;
