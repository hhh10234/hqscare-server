using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.WorkerPortal.Common;

internal sealed class WorkerRejoinDecisionGuard(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerSecurityRepository securityRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    internal async Task<CareTask?> FindOwnedTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetByIdAsync(taskId, cancellationToken);
        if (task is null)
        {
            return null;
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        return orchard is not null && orchard.OwnerId == currentUser.Id ? task : null;
    }

    // Read ownership and decision state again under the caller's care-task security lock.
    internal async Task<Result<PendingDecision>> ReadPendingInLockAsync(
        Guid taskId,
        Guid requestId,
        byte[] expectedTaskRowVersion,
        byte[] expectedRequestRowVersion,
        CancellationToken cancellationToken)
    {
        var task = await FindOwnedTaskAsync(taskId, cancellationToken);
        if (task is null)
        {
            return Result.Failure<PendingDecision>(CareTaskErrors.NotFound(taskId));
        }

        if (!task.RowVersion.SequenceEqual(expectedTaskRowVersion))
        {
            return Result.Failure<PendingDecision>(CommonErrors.ConcurrencyConflict);
        }

        if (!task.IsInvitationActive
            || task.ExecutionMethod != CareTaskExecutionMethod.Worker
            || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<PendingDecision>(CareTaskErrors.InvalidStatusTransition);
        }

        var utcNow = timeProvider.GetUtcNow();
        var root = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, cancellationToken);
        if (state is null || state.IsClosed || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return Result.Failure<PendingDecision>(CareTaskErrors.InvalidStatusTransition);
        }

        var rejoinRequest = await securityRepository.GetRejoinRequestForUpdateAsync(
            task.Id,
            requestId,
            expectedRequestRowVersion,
            cancellationToken);
        if (rejoinRequest is null)
        {
            return Result.Failure<PendingDecision>(WorkerPortalErrors.RequestNotFound);
        }

        if (!rejoinRequest.RowVersion.SequenceEqual(expectedRequestRowVersion))
        {
            return Result.Failure<PendingDecision>(CommonErrors.ConcurrencyConflict);
        }

        if (rejoinRequest.InvitationGeneration != state.InvitationGeneration
            || !string.Equals(rejoinRequest.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal)
            || rejoinRequest.State != WorkerRejoinRequestState.Pending)
        {
            return Result.Failure<PendingDecision>(WorkerPortalErrors.RequestNotPending);
        }

        if (utcNow >= rejoinRequest.ExpiresAt)
        {
            return Result.Failure<PendingDecision>(WorkerPortalErrors.RequestExpired);
        }

        return Result.Success(new PendingDecision(task, rejoinRequest, utcNow));
    }

    internal readonly record struct PendingDecision(CareTask Task, WorkerRejoinRequest Request, DateTimeOffset UtcNow);
}
