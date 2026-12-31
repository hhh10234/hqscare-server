using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.CloseCropSeason;

internal sealed class CloseCropSeasonCommandHandler(
    ICropSeasonCloseRepository cropSeasonRepository,
    IOrchardLayoutSnapshotService snapshotService,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IStageLockTransactionManager? stageLockTransactionManager = null)
    : IRequestHandler<CloseCropSeasonCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(
        CloseCropSeasonCommand request,
        CancellationToken ct)
    {
        if (!SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure<Guid>(SeasonAuthority.Forbidden);
        }

        ct.ThrowIfCancellationRequested();

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
        }

        if (stageLockTransactionManager is null)
        {
            return await CloseLockedAsync(request, originalRowVersion, ct);
        }

        var precheck = await cropSeasonRepository.GetClosePrecheckAsync(request.CropSeasonId, currentUser.Id, ct);
        if (precheck is not { } initialSeason)
        {
            return Result.Failure<Guid>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (!initialSeason.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
        }

        var stageLock = initialSeason.ActiveStageId is { } stageId
            ? await stageLockTransactionManager.BeginStageAndSeasonLockAsync(stageId, request.CropSeasonId, ct)
            : await stageLockTransactionManager.BeginSeasonLockAsync(request.CropSeasonId, ct);
        try
        {
            var result = await CloseLockedAsync(request, originalRowVersion, ct);
            if (result.IsFailure)
            {
                await stageLock.RollbackAsync(CancellationToken.None);
                await stageLock.DisposeAsync();
            }

            return result;
        }
        catch
        {
            await stageLock.RollbackAsync(CancellationToken.None);
            await stageLock.DisposeAsync();
            throw;
        }
    }

    private async Task<Result<Guid>> CloseLockedAsync(CloseCropSeasonCommand request, byte[] originalRowVersion, CancellationToken ct)
    {
        var (season, orchardId, hasUnfinishedTasks) = await cropSeasonRepository.GetForCloseAsync(
            request.CropSeasonId,
            currentUser.Id,
            request.EndDate,
            originalRowVersion,
            ct);

        if (season is null)
        {
            return Result.Failure<Guid>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (!season.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
        }

        var closeResult = season.CloseSeason(request.EndDate, allTasksFinishedOrCancelled: !hasUnfinishedTasks);
        if (closeResult.IsFailure)
        {
            return Result.Failure<Guid>(closeResult.Error);
        }

        var now = timeProvider.GetUtcNow();
        var captureResult = await snapshotService.CaptureAndStageSnapshotAsync(
            orchardId,
            $"Season closed - {season.SeasonName}",
            notes: null,
            OrchardLayoutVersion.SourceTypeCropSeasonClosed,
            cropSeasonId: season.Id,
            cropSeasonName: season.SeasonName,
            capturedByUserId: currentUser.Id,
            capturedAt: now,
            ct);

        if (captureResult.IsFailure)
        {
            return Result.Failure<Guid>(captureResult.Error);
        }

        await changeHistoryRepository.AddAsync(
            ChangeHistory.Create(
                entityType: "CropSeason",
                entityId: season.Id,
                action: "Update",
                changedFields: "Status,EndDate",
                oldValues: JsonSerializer.Serialize(new { Status = nameof(CropSeasonStatus.Active) }),
                newValues: JsonSerializer.Serialize(new
                {
                    Status = nameof(CropSeasonStatus.Closed),
                    EndDate = request.EndDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    CapturedLayoutVersionId = captureResult.Value.Id
                }),
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: now,
                clientIp: clientIpProvider.ClientIp),
            ct);

        return Result.Success(captureResult.Value.Id);
    }
}
