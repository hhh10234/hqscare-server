using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;

public sealed record ClearRowPlantPositionsCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string RowVersion) : ICommand<Result<ClearRowPositionsResponse>>, ISpatialCommand;
