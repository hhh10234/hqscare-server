using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerPhotoUploadAndCompleteCoordinators
{
    public async Task<Result<WorkerAuthorizedPhotoTarget>> AuthorizePrivatePhotoReadAsync(
        WorkerTaskActorContext actor,
        Guid photoId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (photoId == Guid.Empty)
        {
            return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
        }

        context.ChangeTracker.Clear();

        try
        {
            return await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, actor.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, actor.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var authResult = await ValidateActiveWorkerSessionAsync(
                        actor.TaskId,
                        actor.WorkerId,
                        actor.SessionId,
                        actor.Generation,
                        requireOpenTask: false,
                        requireInProgressOnly: false,
                        now,
                        innerCt);
                    if (authResult.IsFailure)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(authResult.Error);
                    }

                    var task = authResult.Value.Task;

                    var attachment = await context.Attachments
                        .AsNoTracking()
                        .SingleOrDefaultAsync(a => a.Id == photoId, innerCt);
                    if (attachment is null
                        || !string.Equals(attachment.EntityType, "CareTask", StringComparison.Ordinal)
                        || attachment.EntityId != actor.TaskId
                        || attachment.FileType != FileType.Photo
                        || attachment.DocumentKind != DocumentKind.CompletionPhoto)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    // 1) Staging / uploaded by caller's current worker session & generation
                    var callerBindingExists = attachment.ActorType == ActorType.WorkerToken
                        && attachment.UploadedBy is null
                        && await context.WorkerPhotoBindings
                            .AsNoTracking()
                            .AnyAsync(
                                b => b.AttachmentId == photoId
                                    && b.CareTaskId == actor.TaskId
                                    && b.WorkerId == actor.WorkerId
                                    && b.WorkerSessionId == actor.SessionId
                                    && b.InvitationGeneration == actor.Generation,
                                innerCt);

                    if (callerBindingExists)
                    {
                        var validCallerStaging = await context.TaskPhotoUploadReservations
                            .AsNoTracking()
                            .AnyAsync(
                                r => r.AttachmentId == photoId
                                    && r.TaskId == actor.TaskId
                                    && r.Status == UploadReservationStatus.Committed
                                    && r.PurgeClaimedAt == null,
                                innerCt);

                        if (validCallerStaging)
                        {
                            return Result.Success(new WorkerAuthorizedPhotoTarget(
                                attachment.Id,
                                attachment.FileUrl,
                                attachment.FileName,
                                attachment.ContentType));
                        }
                    }

                    // 2) Referenced in ready completion projection (Current or History, Worker or Owner E3.O origin)
                    var head = await context.CareTaskCompletionProjectionHeads
                        .AsNoTracking()
                        .SingleOrDefaultAsync(h => h.CareTaskId == actor.TaskId, innerCt);

                    if (head is null
                        || head.Status != ProjectionHeadStatus.Ready
                        || !head.ActiveDatasetId.HasValue
                        || head.CoveredCompletionRevision != task.CompletionRevision)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    var datasetId = head.ActiveDatasetId.Value;
                    var isReferenced = await context.CareTaskCompletionDatasets.AsNoTracking()
                        .AnyAsync(dataset => dataset.Id == datasetId && dataset.CareTaskId == actor.TaskId
                            && dataset.SourceCompletionRevision == task.CompletionRevision
                            && dataset.State == CompletionDatasetState.Published
                            && context.CareTaskCompletionProjectionPhotos.Any(photo => photo.DatasetId == datasetId
                                && photo.AttachmentId == photoId), innerCt);
                    if (!isReferenced)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    var ownerId = await context.MemberOrchards.AsNoTracking()
                        .Where(orchard => orchard.Id == task.MemberOrchardId)
                        .Select(orchard => orchard.OwnerId)
                        .SingleOrDefaultAsync(innerCt);
                    if (await WorkerCompletionPhotoEvidence.UnprovenProjectionPhotos(context, task.Id, datasetId, ownerId)
                        .AnyAsync(photo => photo.AttachmentId == photoId, innerCt))
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    return Result.Success(new WorkerAuthorizedPhotoTarget(
                        attachment.Id,
                        attachment.FileUrl,
                        attachment.FileName,
                        attachment.ContentType));
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerAuthorizedPhotoTarget>(WorkerPortalErrors.SecurityStateUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
