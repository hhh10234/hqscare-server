using System.Data.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Implements Slice 57C SQL coordinators and private photo read authorization through
/// <see cref="WorkerPortalLockCoordinator"/> (ensuring canonical sp_getapplock ordering, clean rollback,
/// zero SQL locks/transactions held across physical blob I/O, and inline completion projection publication).
/// </summary>
internal sealed partial class WorkerPhotoUploadAndCompleteCoordinators(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider,
    IOptions<PhotoStorageOptions> photoStorageOptions,
    IClientIpProvider clientIpProvider)
    : IWorkerPhotoUploadCoordinator,
      IWorkerTaskCompletionCoordinator,
      IWorkerReworkProjection,
      IWorkerPhotoReadAuthorizer
{
    private async Task<Result<(CareTask Task, WorkerTaskSecurityState SecurityState, WorkerPortalSession Session)>>
        ValidateActiveWorkerSessionAsync(
            Guid taskId,
            Guid workerId,
            Guid sessionId,
            int generation,
            bool requireOpenTask,
            bool requireInProgressOnly,
            DateTimeOffset now,
            CancellationToken ct)
    {
        var securityRoot = await context.WorkerSecurityRoots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, ct);
        if (securityRoot is null)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.SecurityStateUnavailable);
        }

        var securityState = await context.WorkerTaskSecurityStates
            .SingleOrDefaultAsync(s => s.CareTaskId == taskId, ct);
        var session = await context.WorkerPortalSessions
            .SingleOrDefaultAsync(s => s.Id == sessionId, ct);

        if (securityState is null
            || securityState.IsClosed
            || securityState.InvitationGeneration != generation
            || !string.Equals(securityState.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
            || session is null
            || session.CareTaskId != taskId
            || session.Purpose != WorkerPortalPurpose.WorkerTask
            || session.WorkerId != workerId
            || session.InvitationGeneration != generation
            || !string.Equals(session.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
            || session.State != WorkerSessionState.Active
            || session.ExpiresAt <= now)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.CredentialRejected);
        }

        var task = await context.CareTasks.SingleOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.NotFound(taskId));
        }

        if (task.ExecutionMethod != CareTaskExecutionMethod.Worker)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (requireInProgressOnly && task.Status != CareTaskStatus.InProgress)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.InvalidStatusTransition);
        }

        if (requireOpenTask && task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.InvalidStatusTransition);
        }

        return Result.Success((task, securityState, session));
    }

    private static bool IsDatabaseException(Exception ex)
        => ex is DbException or TimeoutException
           || ex.InnerException is DbException or TimeoutException;
}
