using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CreateWorkerInvitation;

internal sealed class CreateWorkerInvitationCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerInvitationProtector invitationProtector,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<CreateWorkerInvitationCommand, Result<CreateWorkerInvitationResult>>
{
    public async Task<Result<CreateWorkerInvitationResult>> Handle(
        CreateWorkerInvitationCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CreateWorkerInvitationResult>(CommonErrors.ConcurrencyConflict);
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var task = await careTaskRepository.GetForUpdateAsync(request.TaskId, originalRowVersion, ct);
                if (task is null)
                {
                    return Result.Failure<CreateWorkerInvitationResult>(CareTaskErrors.NotFound(request.TaskId));
                }

                var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
                if (orchard is null || orchard.OwnerId != currentUser.Id)
                {
                    return Result.Failure<CreateWorkerInvitationResult>(CareTaskErrors.NotFound(request.TaskId));
                }

                if (!task.RowVersion.SequenceEqual(originalRowVersion))
                {
                    return Result.Failure<CreateWorkerInvitationResult>(CommonErrors.ConcurrencyConflict);
                }

                if (task.ExecutionMethod != CareTaskExecutionMethod.Worker
                    || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
                {
                    return Result.Failure<CreateWorkerInvitationResult>(CareTaskErrors.InvitationNotAllowed);
                }

                var utcNow = timeProvider.GetUtcNow();
                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, ct);

                if (task.IsInvitationActive
                    && !string.IsNullOrWhiteSpace(task.InvitationProtectedToken)
                    && state is { IsClosed: false }
                    && string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                {
                    var existingRawToken = invitationProtector.UnprotectToken(
                        task.Id,
                        state.InvitationGeneration,
                        task.InvitationProtectedToken);

                    if (existingRawToken is null)
                    {
                        return Result.Failure<CreateWorkerInvitationResult>(WorkerPortalErrors.SecurityStateUnavailable);
                    }

                    var existingDto = new WorkerInvitationResponseDto(
                        task.Id,
                        invitationProtector.BuildInvitationUrl(existingRawToken),
                        state.InvitationGeneration,
                        invitationActive: true,
                        () => RowVersionHelper.ToBase64(task.RowVersion));

                    return Result.Success(new CreateWorkerInvitationResult(existingDto, IsNewlyCreated: false));
                }

                if (state is { IsClosed: false } && state.InvitationGeneration > 0)
                {
                    await securityRepository.InvalidateGenerationCredentialsAsync(
                        task.Id,
                        state.InvitationGeneration,
                        utcNow,
                        "InvitationRotated",
                        ct);
                    state.CloseGeneration(utcNow);
                }

                int nextGeneration;
                if (state is null)
                {
                    nextGeneration = 1;
                    state = WorkerTaskSecurityState.Create(task.Id, nextGeneration, root.RestoreEpoch, utcNow);
                    await securityRepository.AddTaskSecurityStateAsync(state, ct);
                }
                else
                {
                    nextGeneration = state.OpenNextGeneration(root.RestoreEpoch, utcNow);
                }

                var rawToken = invitationProtector.GenerateRawToken();
                var tokenHash = invitationProtector.HashToken(rawToken);
                var protectedToken = invitationProtector.ProtectToken(task.Id, nextGeneration, rawToken);

                var activateResult = task.ActivateInvitation(tokenHash, protectedToken);
                if (activateResult.IsFailure)
                {
                    return Result.Failure<CreateWorkerInvitationResult>(activateResult.Error);
                }

                var history = ChangeHistory.Create(
                    entityType: "CareTask",
                    entityId: task.Id,
                    action: "Update",
                    changedFields: "IsInvitationActive,InvitationGeneration",
                    oldValues: null,
                    newValues: JsonSerializer.Serialize(new { IsInvitationActive = true, Generation = nextGeneration }),
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: utcNow,
                    clientIp: clientIpProvider.ClientIp);

                await changeHistoryRepository.AddAsync(history, ct);

                var createdDto = new WorkerInvitationResponseDto(
                    task.Id,
                    invitationProtector.BuildInvitationUrl(rawToken),
                    nextGeneration,
                    invitationActive: true,
                    () => RowVersionHelper.ToBase64(task.RowVersion));

                return Result.Success(new CreateWorkerInvitationResult(createdDto, IsNewlyCreated: true));
            },
            cancellationToken);
    }
}
