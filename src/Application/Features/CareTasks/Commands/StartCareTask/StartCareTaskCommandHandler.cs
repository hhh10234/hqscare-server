using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.StartCareTask;

internal sealed class StartCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null,
    IWorkerPortalCoordinator? workerPortalCoordinator = null)
    : IRequestHandler<StartCareTaskCommand, Result<CareTaskActionResponseDto>>
{
    public async Task<Result<CareTaskActionResponseDto>> Handle(
        StartCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (workerSecurityRepository is not null
            && workerPortalCoordinator is not null
            && await workerSecurityRepository.GetTaskSecurityStateAsync(request.Id, cancellationToken) is not null)
        {
            return await workerPortalCoordinator.ExecuteAsync(
                [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.Id)],
                ct => ExecuteStartAsync(request, originalRowVersion, ct),
                cancellationToken);
        }

        return await ExecuteStartAsync(request, originalRowVersion, cancellationToken);
    }

    private async Task<Result<CareTaskActionResponseDto>> ExecuteStartAsync(
        StartCareTaskCommand request,
        byte[] originalRowVersion,
        CancellationToken cancellationToken)
    {
        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<CareTaskActionResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CareTaskActionResponseDto>(CareTaskErrors.NotFound(request.Id));
        }

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var now = timeProvider.GetUtcNow();
        var startResult = task.Start(now);
        if (startResult.IsFailure)
        {
            return Result.Failure<CareTaskActionResponseDto>(startResult.Error);
        }

        if (task.ExpectedCare is { } expectedCare
            && (task.ExpectedCareOccurrenceNumber is null || task.ExpectedCareOccurrenceNumber == expectedCare.OccurrenceNumber))
        {
            expectedCare.MarkInProgress();
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Status,StartedAt",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                Status = task.Status.ToString(),
                StartedAt = task.StartedAt?.ToString("o", CultureInfo.InvariantCulture)
            }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new CareTaskActionResponseDto(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status.ToString(),
            StartedAt = task.StartedAt,
            CompletedAt = task.CurrentCompletion?.CompletedAt,
            VerifiedAt = task.VerifiedAt,
            NextExpectedDate = task.NextExpectedDate
        });
    }
}
