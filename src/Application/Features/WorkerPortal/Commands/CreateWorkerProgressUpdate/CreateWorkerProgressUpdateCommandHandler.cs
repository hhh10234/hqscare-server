using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerProgressUpdate;

internal sealed class CreateWorkerProgressUpdateCommandHandler(
    ICareTaskRepository careTaskRepository,
    IWorkerSecurityRepository workerSecurityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerPortalCoordinator workerPortalCoordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CreateWorkerProgressUpdateCommand, Result<WorkerProgressUpdateResponse>>
{
    private static readonly string[] _startedAndProgressChangedFields = ["Status", "StartedAt", "ProgressUpdates"];
    private static readonly string[] _progressOnlyChangedFields = ["ProgressUpdates"];
    public async Task<Result<WorkerProgressUpdateResponse>> Handle(
        CreateWorkerProgressUpdateCommand request,
        CancellationToken cancellationToken)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor)
        {
            return Result.Failure<WorkerProgressUpdateResponse>(WorkerPortalErrors.CredentialRejected);
        }

        if (workerActor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerProgressUpdateResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var expectedRowVersion))
        {
            return Result.Failure<WorkerProgressUpdateResponse>(
                Error.Validation(CareTaskValidationCodes.RowVersionInvalidFormat, "Row version format is invalid."));
        }

        if (!TryParseIssueFlag(request.IssueFlag, out var issueFlag))
        {
            return Result.Failure<WorkerProgressUpdateResponse>(
                Error.Validation(WorkerPortalValidationCodes.IssueFlagInvalid, "Issue flag is invalid."));
        }

        var trimmedNote = request.Note?.Trim() ?? string.Empty;

        return await workerPortalCoordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var now = timeProvider.GetUtcNow();
                var securityRoot = await workerSecurityRepository.GetSecurityRootAsync(ct);
                var securityState = await workerSecurityRepository.GetTaskSecurityStateAsync(request.TaskId, ct);
                var session = await workerSecurityRepository.GetSessionByIdAsync(workerActor.SessionId, ct);

                if (securityState is null
                    || securityState.IsClosed
                    || securityState.InvitationGeneration != workerActor.Generation
                    || !string.Equals(securityState.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
                    || session is null
                    || session.CareTaskId != request.TaskId
                    || session.Purpose != WorkerPortalPurpose.WorkerTask
                    || session.WorkerId != workerActor.WorkerId
                    || session.InvitationGeneration != workerActor.Generation
                    || !string.Equals(session.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
                    || session.State != WorkerSessionState.Active
                    || session.ExpiresAt <= now)
                {
                    return Result.Failure<WorkerProgressUpdateResponse>(WorkerPortalErrors.CredentialRejected);
                }

                var task = await careTaskRepository.GetForUpdateAsync(request.TaskId, expectedRowVersion, ct);
                if (task is null)
                {
                    return Result.Failure<WorkerProgressUpdateResponse>(CareTaskErrors.NotFound(request.TaskId));
                }

                if (task.ExecutionMethod != CareTaskExecutionMethod.Worker)
                {
                    return Result.Failure<WorkerProgressUpdateResponse>(WorkerPortalErrors.CredentialRejected);
                }

                if (!task.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
                {
                    return Result.Failure<WorkerProgressUpdateResponse>(CommonErrors.ConcurrencyConflict);
                }

                var previousStatus = task.Status;
                var progressResult = task.AddProgress(workerActor.WorkerId, now, trimmedNote, issueFlag);
                if (progressResult.IsFailure)
                {
                    return Result.Failure<WorkerProgressUpdateResponse>(progressResult.Error);
                }

                var progress = progressResult.Value;
                var changedFields = previousStatus == CareTaskStatus.Scheduled
                    ? JsonSerializer.Serialize(_startedAndProgressChangedFields)
                    : JsonSerializer.Serialize(_progressOnlyChangedFields);
                var oldValues = JsonSerializer.Serialize(new { Status = previousStatus.ToString() });
                var newValues = JsonSerializer.Serialize(new
                {
                    Status = task.Status.ToString(),
                    ProgressUpdateId = progress.Id,
                    WorkerId = workerActor.WorkerId,
                    IssueFlag = issueFlag.ToString(),
                    UpdateTime = progress.UpdateTime
                });

                await changeHistoryRepository.AddAsync(
                    ChangeHistory.Create(
                        entityType: "CareTask",
                        entityId: task.Id,
                        action: "Update",
                        changedFields: changedFields,
                        oldValues: oldValues,
                        newValues: newValues,
                        reason: null,
                        changedBy: null,
                        actorType: ActorType.WorkerToken,
                        changedAt: now,
                        clientIp: clientIpProvider.ClientIp),
                    ct);

                return Result.Success(new WorkerProgressUpdateResponse(
                    progress.Id,
                    task.Id,
                    progress.Note,
                    issueFlag.ToString(),
                    progress.UpdateTime,
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }

    private static bool TryParseIssueFlag(string? value, out ProgressIssue issueFlag)
    {
        issueFlag = ProgressIssue.None;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        switch (value.Trim())
        {
            case nameof(ProgressIssue.None):
                issueFlag = ProgressIssue.None;
                return true;
            case nameof(ProgressIssue.MaterialShortage):
                issueFlag = ProgressIssue.MaterialShortage;
                return true;
            case nameof(ProgressIssue.ToolIssue):
                issueFlag = ProgressIssue.ToolIssue;
                return true;
            default:
                return false;
        }
    }
}
