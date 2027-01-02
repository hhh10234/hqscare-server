using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;

public sealed record RelocateOrchardCommand(
    Guid OrchardId,
    PositionCoordinates TargetCenter,
    string BoundaryRowVersion) : ICommand<Result<RelocateOrchardResponse>>, IOrchardBoundaryCommand;
