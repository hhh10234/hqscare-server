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

namespace HQSCare.Application.Features.WorkerPortal.Commands.RevokeWorkerInvitation;

internal sealed class RevokeWorkerInvitationCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IWorkerSecurityRepository securityRepository,
    IChangeHistoryRepository changeHistoryRepository,
    IWorkerPortalCoordinator coordinator,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider)
    : IRequestHandler<RevokeWorkerInvitationCommand, Result<RevokeWorkerInvitationResponseDto>>
{
    public async Task<Result<RevokeWorkerInvitationResponseDto>> Handle(
        RevokeWorkerInvitationCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<RevokeWorkerInvitationResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId)],
            async ct =>
            {
                var task = await careTaskRepository.GetForUpdateAsync(request.TaskId, originalRowVersion, ct);
                if (task is null)
                {
                    return Result.Failure<RevokeWorkerInvitationResponseDto>(CareTaskErrors.NotFound(request.TaskId));
                }

                var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
                if (orchard is null || orchard.OwnerId != currentUser.Id)
                {
                    return Result.Failure<RevokeWorkerInvitationResponseDto>(CareTaskErrors.NotFound(request.TaskId));
                }

                if (!task.RowVersion.SequenceEqual(originalRowVersion))
                {
                    return Result.Failure<RevokeWorkerInvitationResponseDto>(CommonErrors.ConcurrencyConflict);
                }

                var utcNow = timeProvider.GetUtcNow();
                var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, ct);

                if (task.IsInvitationActive)
                {
                    task.DeactivateInvitation();
                    if (state is not null)
                    {
                        state.CloseGeneration(utcNow);
                        await securityRepository.InvalidateGenerationCredentialsAsync(
                            task.Id,
                            state.InvitationGeneration,
                            utcNow,
                            "OwnerRevoked",
                            ct);
                    }

                    var history = ChangeHistory.Create(
                        entityType: "CareTask",
                        entityId: task.Id,
                        action: "Update",
                        changedFields: "IsInvitationActive",
                        oldValues: JsonSerializer.Serialize(new { IsInvitationActive = true }),
                        newValues: JsonSerializer.Serialize(new { IsInvitationActive = false }),
                        reason: null,
                        changedBy: currentUser.Id,
                        actorType: ActorType.User,
                        changedAt: utcNow,
                        clientIp: clientIpProvider.ClientIp);

                    await changeHistoryRepository.AddAsync(history, ct);
                }

                return Result.Success(new RevokeWorkerInvitationResponseDto(
                    task.Id,
                    invitationActive: false,
                    () => RowVersionHelper.ToBase64(task.RowVersion)));
            },
            cancellationToken);
    }
}
