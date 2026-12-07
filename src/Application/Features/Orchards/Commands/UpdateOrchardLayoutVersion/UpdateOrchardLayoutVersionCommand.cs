using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;

public sealed record UpdateOrchardLayoutVersionCommand(
    Guid OrchardId,
    Guid VersionId,
    string VersionName,
    string? Notes) : ICommand<Result<OrchardLayoutVersionSummaryDto>>, ISpatialCommand, IOrchardLayoutVersionMetadataParameters;
