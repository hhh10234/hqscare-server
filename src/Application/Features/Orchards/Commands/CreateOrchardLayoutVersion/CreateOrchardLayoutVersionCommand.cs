using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;

public sealed record CreateOrchardLayoutVersionCommand(
    Guid OrchardId,
    string VersionName,
    string? Notes,
    Guid? CropSeasonId) : ICommand<Result<OrchardLayoutVersionSummaryDto>>, ISpatialCommand, IOrchardLayoutVersionMetadataParameters;
