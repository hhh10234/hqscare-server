using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.DeleteOrchardLayoutVersion;

public sealed record DeleteOrchardLayoutVersionCommand(
    Guid OrchardId,
    Guid VersionId) : ICommand<Result>, ISpatialCommand;
