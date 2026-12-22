using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerPhotoUploadAndCompleteCoordinators
{
    public async Task<Result<IReadOnlyList<WorkerPhotoClaimCandidate>>> PreflightQueryCandidatePhotosAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        byte[] expectedRowVersion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(photoAttachmentIds);
        ArgumentNullException.ThrowIfNull(expectedRowVersion);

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
                    var validation = await ValidateCompleteCandidatesAsync(
                        actor,
                        photoAttachmentIds,
                        expectedRowVersion,
                        trackTaskForUpdate: false,
                        now,
                        innerCt);
                    if (validation.IsFailure)
                    {
                        return Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(validation.Error);
                    }

                    var candidates = validation.Value.OrderedAttachments
                        .Select(a => new WorkerPhotoClaimCandidate(
                            a.Id,
                            a.FileUrl,
                            a.FileName,
                            a.ContentType,
                            a.FileSize,
                            a.UploadedAt))
                        .ToArray();

                    return Result.Success<IReadOnlyList<WorkerPhotoClaimCandidate>>(candidates);
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(WorkerPortalErrors.SecurityStateUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<Result<WorkerCompleteTaskResponse>> ExecuteAtomicCompletionAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        string? normalizedCompletionNotes,
        byte[] expectedRowVersion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(photoAttachmentIds);
        ArgumentNullException.ThrowIfNull(expectedRowVersion);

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
                    var validation = await ValidateCompleteCandidatesAsync(
                        actor,
                        photoAttachmentIds,
                        expectedRowVersion,
                        trackTaskForUpdate: true,
                        now,
                        innerCt);
                    if (validation.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponse>(validation.Error);
                    }

                    var (task, securityState, _, reservations) = validation.Value;

                    foreach (var reservation in reservations)
                    {
                        reservation.MarkReferenced(now);
                    }

                    var reportResult = task.ReportCompletion(
                        now,
                        photoAttachmentIds,
                        normalizedCompletionNotes,
                        actor.WorkerId);
                    if (reportResult.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponse>(reportResult.Error);
                    }

                    securityState.CloseGeneration(now);

                    var sessionsToRevoke = await context.WorkerPortalSessions
                        .Where(s => s.CareTaskId == actor.TaskId
                            && s.InvitationGeneration == actor.Generation
                            && (s.State == WorkerSessionState.Active || s.State == WorkerSessionState.Consumed))
                        .ToListAsync(innerCt);

                    foreach (var session in sessionsToRevoke)
                    {
                        if (session.State == WorkerSessionState.Active)
                        {
                            session.Revoke(now, "TaskCompleted");
                        }
                    }

                    var openRejoins = await context.WorkerRejoinRequests
                        .Where(r => r.CareTaskId == actor.TaskId
                            && r.InvitationGeneration == actor.Generation
                            && (r.State == WorkerRejoinRequestState.Pending || r.State == WorkerRejoinRequestState.Approved))
                        .ToListAsync(innerCt);

                    foreach (var rejoin in openRejoins)
                    {
                        rejoin.Invalidate(now);
                    }

                    var openAdmissionHolds = await context.WorkerRejoinAdmissionReservations
                        .Where(r => r.CareTaskId == actor.TaskId
                            && r.InvitationGeneration == actor.Generation
                            && r.State == WorkerReservationState.Reserved)
                        .ToListAsync(innerCt);

                    foreach (var hold in openAdmissionHolds)
                    {
                        hold.Invalidate();
                    }

                    var projResult = await PublishInlineCompletionProjectionAsync(
                        task,
                        actor.SessionId,
                        now,
                        innerCt);
                    if (projResult.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponse>(projResult.Error);
                    }

                    var newValuesJson = JsonSerializer.Serialize(new
                    {
                        Status = CareTaskStatus.Completed.ToString(),
                        CompletedByWorkerId = actor.WorkerId,
                        CompletedAt = now,
                        PhotoCount = photoAttachmentIds.Count
                    });

                    await context.ChangeHistories.AddAsync(
                        ChangeHistory.Create(
                            entityType: "CareTask",
                            entityId: task.Id,
                            action: "StatusChange",
                            changedFields: "[\"Status\",\"CompletedAt\",\"CompletionPayload\"]",
                            oldValues: "{\"Status\":\"InProgress\"}",
                            newValues: newValuesJson,
                            reason: null,
                            changedBy: null,
                            actorType: ActorType.WorkerToken,
                            changedAt: now,
                            clientIp: clientIpProvider.ClientIp),
                        innerCt);

                    try
                    {
                        await context.SaveChangesAsync(innerCt);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        return Result.Failure<WorkerCompleteTaskResponse>(CommonErrors.ConcurrencyConflict);
                    }

                    return Result.Success(new WorkerCompleteTaskResponse(
                        task.Id,
                        task.Status.ToString(),
                        task.StartedAt,
                        task.CompletedAt,
                        Convert.ToBase64String(task.RowVersion)));
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerCompleteTaskResponse>(WorkerPortalErrors.CommitAmbiguous);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<Result<(
        CareTask Task,
        WorkerTaskSecurityState SecurityState,
        IReadOnlyList<Attachment> OrderedAttachments,
        IReadOnlyList<TaskPhotoUploadReservation> Reservations)>>
        ValidateCompleteCandidatesAsync(
            WorkerTaskActorContext actor,
            IReadOnlyList<Guid> photoAttachmentIds,
            byte[] expectedRowVersion,
            bool trackTaskForUpdate,
            DateTimeOffset now,
            CancellationToken ct)
    {
        var authResult = await ValidateActiveWorkerSessionAsync(
            actor.TaskId,
            actor.WorkerId,
            actor.SessionId,
            actor.Generation,
            requireOpenTask: true,
            requireInProgressOnly: true,
            now,
            ct);
        if (authResult.IsFailure)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                authResult.Error);
        }

        var (task, securityState, _) = authResult.Value;
        if (!task.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CommonErrors.ConcurrencyConflict);
        }

        if (trackTaskForUpdate)
        {
            context.Entry(task).Property(t => t.RowVersion).OriginalValue = [.. expectedRowVersion];
        }

        var historicPhotoIds = new HashSet<Guid>();
        if (task.CompletionPayload?.History is { Count: > 0 } history)
        {
            foreach (var histRecord in history)
            {
                foreach (var oldPhotoId in histRecord.PhotoAttachmentIds)
                {
                    historicPhotoIds.Add(oldPhotoId);
                }
            }
        }

        if (photoAttachmentIds.Any(historicPhotoIds.Contains))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto);
        }

        var attachments = await context.Attachments
            .Where(a => photoAttachmentIds.Contains(a.Id)
                && a.EntityType == "CareTask"
                && a.EntityId == actor.TaskId
                && a.FileType == FileType.Photo
                && a.DocumentKind == DocumentKind.CompletionPhoto
                && a.ActorType == ActorType.WorkerToken
                && a.UploadedBy == null)
            .ToListAsync(ct);

        if (attachments.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var bindings = await context.WorkerPhotoBindings
            .Where(b => photoAttachmentIds.Contains(b.AttachmentId)
                && b.CareTaskId == actor.TaskId
                && b.WorkerId == actor.WorkerId
                && b.WorkerSessionId == actor.SessionId
                && b.InvitationGeneration == actor.Generation)
            .ToListAsync(ct);

        if (bindings.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var reservations = await context.TaskPhotoUploadReservations
            .Where(r => r.AttachmentId.HasValue
                && photoAttachmentIds.Contains(r.AttachmentId.Value)
                && r.TaskId == actor.TaskId
                && r.ActorType == ActorType.WorkerToken
                && r.WorkerSessionId == actor.SessionId
                && r.InvitationGeneration == actor.Generation
                && r.Status == UploadReservationStatus.Committed
                && r.PurgeClaimedAt == null)
            .ToListAsync(ct);

        if (reservations.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var attById = attachments.ToDictionary(a => a.Id);
        var ordered = photoAttachmentIds.Select(id => attById[id]).ToArray();

        return Result.Success((
            task,
            securityState,
            (IReadOnlyList<Attachment>)ordered,
            (IReadOnlyList<TaskPhotoUploadReservation>)reservations));
    }
}
