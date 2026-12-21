using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.CreateOrchardLayoutVersion;

internal sealed class CreateOrchardLayoutVersionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IOrchardLayoutVersionRepository layoutVersionRepository,
    ICropSeasonRepository cropSeasonRepository,
    IOrchardLayoutSnapshotService snapshotService,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CreateOrchardLayoutVersionCommand, Result<OrchardLayoutVersionSummaryResponse>>
{
    public async Task<Result<OrchardLayoutVersionSummaryResponse>> Handle(
        CreateOrchardLayoutVersionCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsNoTrackingAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<OrchardLayoutVersionSummaryResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var manualCount = await layoutVersionRepository.CountManualVersionsAsync(orchard.Id, ct);
        if (manualCount >= OrchardLayoutVersion.MaxManualVersionsPerOrchard)
        {
            return Result.Failure<OrchardLayoutVersionSummaryResponse>(OrchardLayoutVersionErrors.MaxManualVersionsExceeded);
        }

        string? cropSeasonName = null;
        if (request.CropSeasonId.HasValue)
        {
            var season = await cropSeasonRepository.GetForRenameAsync(request.CropSeasonId.Value, ct);
            if (season is null || season.Zone?.MemberOrchardId != orchard.Id || season.Status == CropSeasonStatus.Cancelled)
            {
                return Result.Failure<OrchardLayoutVersionSummaryResponse>(CropSeasonErrors.NotFound(request.CropSeasonId.Value));
            }

            cropSeasonRepository.TrackBusinessLink(season);
            cropSeasonName = season.SeasonName;
        }

        var now = timeProvider.GetUtcNow();
        var captureResult = await snapshotService.CaptureAndStageSnapshotAsync(
            orchard.Id,
            request.VersionName.Trim(),
            string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            OrchardLayoutVersion.SourceTypeManual,
            request.CropSeasonId,
            cropSeasonName,
            currentUser.Id,
            now,
            ct);

        if (captureResult.IsFailure)
        {
            return Result.Failure<OrchardLayoutVersionSummaryResponse>(captureResult.Error);
        }

        var version = captureResult.Value;

        await changeHistoryRepository.AddAsync(
            ChangeHistory.Create(
                entityType: "OrchardLayoutVersion",
                entityId: version.Id,
                action: "Create",
                changedFields: "VersionName,SourceType,ZoneCount,RowCount,PositionCount",
                oldValues: null,
                newValues: JsonSerializer.Serialize(new
                {
                    version.VersionNumber,
                    version.VersionName,
                    version.SourceType,
                    version.CropSeasonId,
                    version.ZoneCount,
                    version.RowCount,
                    version.PositionCount
                }),
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: now),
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
