using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;

public sealed record RelocateOrchardCommand(
    Guid OrchardId,
    PositionCoordinatesDto TargetCenter,
    string BoundaryRowVersion) : ICommand<Result<RelocateOrchardResponseDto>>, ISpatialCommand;
