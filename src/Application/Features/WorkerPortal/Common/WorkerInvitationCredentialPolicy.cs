using HQSCare.Application.Common.Security;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.WorkerPortal.Common;

internal static class WorkerInvitationCredentialPolicy
{
    public static bool IsBootstrapCredentialValid(
        WorkerPortalSession? session,
        CareTask? task,
        WorkerTaskSecurityState? state,
        WorkerSecurityRoot root,
        WorkerJoinActorContext actor,
        DateTimeOffset now)
    {
        if (session is null
            || session.Purpose != WorkerPortalPurpose.WorkerJoin
            || session.CareTaskId != actor.TaskId
            || session.InvitationGeneration != actor.Generation
            || !string.Equals(session.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
        {
            return false;
        }

        if (session.State is WorkerSessionState.Revoked or WorkerSessionState.Invalidated or WorkerSessionState.Expired
            || (session.State == WorkerSessionState.Active && now >= session.ExpiresAt))
        {
            return false;
        }

        return IsInvitationAvailable(task, state, actor.Generation, root.RestoreEpoch);
    }

    public static bool IsInvitationAvailable(
        CareTask? task, WorkerTaskSecurityState? state, int generation, string restoreEpoch)
    {
        return task is not null
            && task.IsInvitationActive
            && task.ExecutionMethod == CareTaskExecutionMethod.Worker
            && task.Status is CareTaskStatus.Scheduled or CareTaskStatus.InProgress
            && state is not null
            && !state.IsClosed
            && state.InvitationGeneration == generation
            && string.Equals(state.RestoreEpoch, restoreEpoch, StringComparison.Ordinal);
    }
}
