using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;

public sealed record UpdateOrchardLayoutVersionCommand(
    Guid OrchardId,
    Guid VersionId,
    string VersionName,
    string? Notes) : ICommand<Result<OrchardLayoutVersionSummaryResponse>>, ISpatialCommand, IOrchardLayoutVersionMetadataParameters;
