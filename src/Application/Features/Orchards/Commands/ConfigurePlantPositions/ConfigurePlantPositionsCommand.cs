using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;

public sealed record ConfigurePlantPositionsCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid RowId,
    string Mode,
    int Count,
    string LayoutSnapshotToken) : ICommand<Result<ConfigurePlantPositionsResponse>>, ISpatialCommand;
