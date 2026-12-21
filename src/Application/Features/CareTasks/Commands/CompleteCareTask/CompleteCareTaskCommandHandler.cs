using System.Globalization;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CareTasks.Commands.CompleteCareTask;

internal sealed class CompleteCareTaskCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IAttachmentRepository attachmentRepository,
    IFileStorage fileStorage,
    IChangeHistoryRepository changeHistoryRepository,
    CareTaskPhotoCompletionContext photoCompletionContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IWorkerSecurityRepository? workerSecurityRepository = null)
    : IRequestHandler<CompleteCareTaskCommand, Result<CareTaskActionResponse>>
{
    public async Task<Result<CareTaskActionResponse>> Handle(
        CompleteCareTaskCommand request,
        CancellationToken cancellationToken)
    {
        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponse>(CommonErrors.ConcurrencyConflict);
        }

        var task = await careTaskRepository.GetWithDetailsByIdAsync(request.Id, cancellationToken);
        if (task is null)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.NotFound(request.Id));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, cancellationToken);
        if (orchard is null || !orchard.OwnerId.HasValue || orchard.OwnerId.Value != currentUser.Id)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.NotFound(request.Id));
        }

        if (task.ExecutionMethod == CareTaskExecutionMethod.Worker)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.OnlyWorkerCanReportCompletion);
        }

        var ownerId = orchard.OwnerId.Value;

        if (!task.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<CareTaskActionResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (task.Status != CareTaskStatus.InProgress)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.InvalidStatusTransition);
        }

        if (request.PhotoAttachmentIds is null ||
            request.PhotoAttachmentIds.Count == 0 ||
            request.PhotoAttachmentIds.Any(id => id == Guid.Empty))
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.CompletionReportRequired);
        }

        var distinctIds = request.PhotoAttachmentIds.Distinct().ToList();
        if (distinctIds.Count != request.PhotoAttachmentIds.Count)
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var historicPhotoIds = task.CompletionHistory
            .SelectMany(h => h.PhotoAttachmentIds)
            .Concat(task.CurrentCompletion?.PhotoAttachmentIds ?? [])
            .ToHashSet();

        if (distinctIds.Any(historicPhotoIds.Contains))
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto);
        }

        var attachments = await attachmentRepository.GetByIdsAndTaskIdAsync(distinctIds, task.Id, cancellationToken);
        if (attachments.Count != distinctIds.Count ||
            attachments.Any(a => !IsValidCompletionAttachment(a, task.Id, ownerId)))
        {
            return Result.Failure<CareTaskActionResponse>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        foreach (var attachment in attachments)
        {
            bool exists;
            try
            {
                exists = await fileStorage.ExistsAsync(attachment.FileUrl, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or HttpRequestException ||
                                       ex.InnerException is IOException or TimeoutException or HttpRequestException)
            {
                return Result.Failure<CareTaskActionResponse>(StorageErrors.BlobUnavailable);
            }

            if (!exists)
            {
                return Result.Failure<CareTaskActionResponse>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
            }
        }

        var now = timeProvider.GetUtcNow();
        var reportResult = task.ReportCompletion(now, distinctIds, request.CompletionNotes, actingWorkerId: null);
        if (reportResult.IsFailure)
        {
            return Result.Failure<CareTaskActionResponse>(reportResult.Error);
        }

        var history = ChangeHistory.Create(
            entityType: "CareTask",
            entityId: task.Id,
            action: "Update",
            changedFields: "Status,CompletedAt,CurrentCompletion,IsInvitationActive",
            oldValues: null,
            newValues: JsonSerializer.Serialize(new
            {
                Status = task.Status.ToString(),
                CompletedAt = task.CompletedAt?.ToString("o", CultureInfo.InvariantCulture),
                PhotoAttachmentIds = distinctIds
            }),
            reason: null,
            changedBy: ownerId,
            actorType: ActorType.User,
            changedAt: now,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        if (workerSecurityRepository is not null)
        {
            var taskSecurityState = await workerSecurityRepository.GetTaskSecurityStateAsync(task.Id, cancellationToken);
            if (taskSecurityState is not null)
            {
                taskSecurityState.CloseGeneration(now);
                await workerSecurityRepository.InvalidateGenerationCredentialsAsync(
                    task.Id,
                    taskSecurityState.InvitationGeneration,
                    now,
                    "TaskCompleted",
                    cancellationToken);
            }
        }

        photoCompletionContext.MarkPending(task.Id, ownerId, distinctIds);

        return Result.Success(new CareTaskActionResponse(() => RowVersionHelper.ToBase64(task.RowVersion))
        {
            Id = task.Id,
            Status = task.Status.ToString(),
            StartedAt = task.StartedAt,
            CompletedAt = task.CompletedAt,
            VerifiedAt = task.VerifiedAt,
            NextExpectedDate = task.NextExpectedDate
        });
    }

    private static bool IsValidCompletionAttachment(Attachment attachment, Guid taskId, Guid ownerId) =>
        attachment.EntityType == "CareTask" &&
        attachment.EntityId == taskId &&
        attachment.FileType == FileType.Photo &&
        attachment.DocumentKind == DocumentKind.CompletionPhoto &&
        attachment.ActorType == ActorType.User &&
        attachment.UploadedBy == ownerId;
}
