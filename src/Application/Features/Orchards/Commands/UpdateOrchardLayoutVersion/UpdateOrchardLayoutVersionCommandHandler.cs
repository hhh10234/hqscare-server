using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateOrchardLayoutVersion;

internal sealed class UpdateOrchardLayoutVersionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardLayoutVersionRepository layoutVersionRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdateOrchardLayoutVersionCommand, Result<OrchardLayoutVersionSummaryResponse>>
{
    public async Task<Result<OrchardLayoutVersionSummaryResponse>> Handle(
        UpdateOrchardLayoutVersionCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<OrchardLayoutVersionSummaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var version = await layoutVersionRepository.GetByIdAsync(orchard.Id, request.VersionId, ct);
        if (version is null)
        {
            return Result.Failure<OrchardLayoutVersionSummaryResponse>(OrchardLayoutVersionErrors.NotFound(request.VersionId));
        }

        var oldValues = JsonSerializer.Serialize(new
        {
            version.VersionName,
            version.Notes
        });

        version.UpdateMetadata(request.VersionName, request.Notes);

        var newValues = JsonSerializer.Serialize(new
        {
            version.VersionName,
            version.Notes
        });

        await changeHistoryRepository.AddAsync(
            ChangeHistory.Create(
                entityType: "OrchardLayoutVersion",
                entityId: version.Id,
                action: "Update",
                changedFields: "VersionName,Notes",
                oldValues: oldValues,
                newValues: newValues,
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: timeProvider.GetUtcNow()),
            ct);

        return Result.Success(new OrchardLayoutVersionSummaryResponse(
            version.Id,
            version.MemberOrchardId,
            version.VersionNumber,
            version.VersionName,
            version.Notes,
            version.SourceType,
            version.CropSeasonId,
            version.CropSeasonName,
            version.CapturedAt,
            version.ZoneCount,
            version.RowCount,
            version.PositionCount,
            version.ActivePlantCount));
    }
}
