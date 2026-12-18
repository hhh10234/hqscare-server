using System.Security.Cryptography;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.WorkerPortal.Common;

namespace HQSCare.Application.Features.WorkerPortal.Commands.BootstrapWorker;

internal sealed class BootstrapWorkerCommandHandler(
    IWorkerSecurityRepository securityRepository,
    IWorkerInvitationProtector invitationProtector,
    IWorkerTokenIssuer tokenIssuer,
    IWorkerPortalCoordinator coordinator,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<BootstrapWorkerCommand, Result<WorkerBootstrapResponse>>
{
    public async Task<Result<WorkerBootstrapResponse>> Handle(
        BootstrapWorkerCommand request,
        CancellationToken cancellationToken)
    {
        var shapeResult = WorkerInvitationCapabilityEvaluator.EvaluateTokenShape(request.InvitationToken);
        if (shapeResult.IsFailure)
        {
            return Result.Failure<WorkerBootstrapResponse>(WorkerPortalErrors.InvitationRejected);
        }

        var tokenHash = invitationProtector.HashToken(request.InvitationToken!);
        var preTask = await securityRepository.FindTaskByInvitationTokenHashAsync(tokenHash, cancellationToken);
        if (preTask is null
            || !preTask.IsInvitationActive
            || preTask.ExecutionMethod != CareTaskExecutionMethod.Worker
            || preTask.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<WorkerBootstrapResponse>(WorkerPortalErrors.InvitationRejected);
        }

        var preRoot = await securityRepository.GetSecurityRootAsync(cancellationToken);
        var preState = await securityRepository.GetTaskSecurityStateAsync(preTask.Id, cancellationToken);
        if (preState is null
            || preState.IsClosed
            || !string.Equals(preState.RestoreEpoch, preRoot.RestoreEpoch, StringComparison.Ordinal))
        {
            return Result.Failure<WorkerBootstrapResponse>(WorkerPortalErrors.InvitationRejected);
        }

        if (rateLimiter is not null)
        {
            var rateLimitResult = await rateLimiter.CheckAndConsumeBootstrapAsync(
                clientIpProvider.ClientIp ?? "unknown",
                tokenHash,
                cancellationToken);
            if (rateLimitResult.IsFailure)
            {
                return Result.Failure<WorkerBootstrapResponse>(rateLimitResult.Error);
            }
        }

        return await coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, preTask.Id)],
            async ct =>
            {
                var task = await securityRepository.FindTaskByInvitationTokenHashAsync(tokenHash, ct);
                if (task is null
                    || task.Id != preTask.Id
                    || !task.IsInvitationActive
                    || task.ExecutionMethod != CareTaskExecutionMethod.Worker
                    || task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
                {
                    return Result.Failure<WorkerBootstrapResponse>(WorkerPortalErrors.InvitationRejected);
                }

                var root = await securityRepository.GetSecurityRootAsync(ct);
                var state = await securityRepository.GetTaskSecurityStateAsync(task.Id, ct);
                if (state is null
                    || state.IsClosed
                    || !string.Equals(state.RestoreEpoch, root.RestoreEpoch, StringComparison.Ordinal))
                {
                    return Result.Failure<WorkerBootstrapResponse>(WorkerPortalErrors.InvitationRejected);
                }

                var utcNow = timeProvider.GetUtcNow();
                var sessionId = Guid.NewGuid();
                var admissionReceiptId = GenerateAdmissionReceiptId();
                var issued = tokenIssuer.IssueWorkerJoinToken(
                    sessionId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch);

                var session = WorkerPortalSession.CreateWorkerJoin(
                    sessionId,
                    task.Id,
                    state.InvitationGeneration,
                    root.RestoreEpoch,
                    admissionReceiptId,
                    issued.Kid,
                    issued.Jti,
                    utcNow,
                    issued.ExpiresAt);

                await securityRepository.AddSessionAsync(session, ct);

                return Result.Success(new WorkerBootstrapResponse(
                    issued.AccessToken,
                    "Bearer",
                    issued.ExpiresAt,
                    admissionReceiptId));
            },
            cancellationToken);
    }

    private static string GenerateAdmissionReceiptId()
    {
        var bytes = RandomNumberGenerator.GetBytes(16);
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
