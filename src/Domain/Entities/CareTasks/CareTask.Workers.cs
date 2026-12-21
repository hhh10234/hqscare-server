using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class CareTask
{
    public Result ActivateInvitation(string tokenHash, string protectedToken)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure(CareTaskErrors.InvitationNotAllowed);
        }

        if (ExecutionMethod != CareTaskExecutionMethod.Worker)
        {
            return Result.Failure(CareTaskErrors.InvitationNotAllowed);
        }

        if (string.IsNullOrWhiteSpace(tokenHash) || string.IsNullOrWhiteSpace(protectedToken))
        {
            return Result.Failure(CareTaskErrors.InvitationInvalid);
        }

        InvitationTokenHash = tokenHash.Trim();
        InvitationProtectedToken = protectedToken.Trim();
        IsInvitationActive = true;
        return Result.Success();
    }

    public void DeactivateInvitation()
    {
        IsInvitationActive = false;
    }

    public Result<CareTaskWorker> JoinWorker(Worker worker, DateTimeOffset joinedAt)
    {
        if (Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.InvalidStatusTransition);
        }

        if (!IsInvitationActive)
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.InvitationInvalid);
        }

        if (worker.MemberOrchardId != MemberOrchardId)
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.CrossOrchardTarget);
        }

        if (_assignedWorkers.Any(w => w.WorkerId == worker.Id))
        {
            return Result.Failure<CareTaskWorker>(CareTaskErrors.DuplicateAssignment);
        }

        if (_assignedWorkers.Count != 0)
        {
            return Result.Failure<CareTaskWorker>(WorkerPortalErrors.TaskAlreadyAssigned);
        }

        var careTaskWorker = CareTaskWorker.Create(Id, worker.Id, joinedAt);
        _assignedWorkers.Add(careTaskWorker);
        return Result.Success(careTaskWorker);
    }
}
