using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards.Commands.CopyLayoutFromVersion;

public sealed record CopyLayoutFromVersionCommand(
    Guid OrchardId,
    Guid ZoneId,
    Guid VersionId,
    Guid SourceZoneId,
    bool IncludePositions,
    string ZoneRowVersion) : ICommand<Result<AutoGenerateZoneLayoutResponse>>, ISpatialCommand;
