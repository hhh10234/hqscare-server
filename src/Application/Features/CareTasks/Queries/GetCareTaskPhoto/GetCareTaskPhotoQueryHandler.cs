using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.ValueObjects;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;

internal sealed class GetCareTaskPhotoQueryHandler(
    ICareTaskRepository careTaskRepository,
    IOrchardQueries orchardQueries,
    IAttachmentRepository attachmentRepository,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    ILogger<GetCareTaskPhotoQueryHandler> logger)
    : IRequestHandler<GetCareTaskPhotoQuery, Result<CareTaskPhotoStreamResponse>>
{
    public async Task<Result<CareTaskPhotoStreamResponse>> Handle(
        GetCareTaskPhotoQuery request,
        CancellationToken ct)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, ct);
        if (task is null)
        {
            return Result.Failure<CareTaskPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!await orchardQueries.OrchardBelongsToOwnerAsync(task.MemberOrchardId, currentUser.Id, ct))
        {
            return Result.Failure<CareTaskPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        var attachment = await attachmentRepository.GetByIdAndTaskIdAsync(request.PhotoId, request.TaskId, ct);
        if (attachment is null)
        {
            return Result.Failure<CareTaskPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (attachment.Id != request.PhotoId ||
            attachment.EntityType != "CareTask" ||
            attachment.EntityId != request.TaskId ||
            attachment.FileType != FileType.Photo ||
            attachment.DocumentKind != DocumentKind.CompletionPhoto ||
            !await CanReadPhotoAsync(task, attachment, ct))
        {
            return Result.Failure<CareTaskPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        Stream? stream = null;
        var isTransferred = false;
        try
        {
            try
            {
                stream = await fileStorage.OpenReadAsync(attachment.FileUrl, ct);
            }
            catch (FileNotFoundException)
            {
                logger.LogWarning(
                    "Physical blob not found for Task {TaskId}, Photo {PhotoId}",
                    request.TaskId,
                    request.PhotoId);
                return Result.Failure<CareTaskPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
            }
            catch (IOException ex)
            {
                logger.LogError(
                    "Storage outage occurred for Task {TaskId}, Photo {PhotoId}. ErrorType: {ErrorType}",
                    request.TaskId,
                    request.PhotoId,
                    ex.GetType().Name);
                return Result.Failure<CareTaskPhotoStreamResponse>(StorageErrors.BlobUnavailable);
            }

            ct.ThrowIfCancellationRequested();

            var dto = new CareTaskPhotoStreamResponse(
                stream,
                attachment.ContentType,
                attachment.FileName,
                attachment.FileSize);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Private care task photo stream granted for Task {TaskId}, Photo {PhotoId} by Owner {OwnerId}",
                    request.TaskId,
                    request.PhotoId,
                    currentUser.Id);
            }

            isTransferred = true;
            return Result.Success(dto);
        }
        finally
        {
            if (!isTransferred && stream is not null)
            {
                await stream.DisposeAsync();
            }
        }
    }

    private async Task<bool> CanReadPhotoAsync(CareTask task, Attachment photo, CancellationToken ct)
    {
        if (photo.ActorType == ActorType.User)
        {
            return photo.UploadedBy == currentUser.Id;
        }

        if (photo.ActorType != ActorType.WorkerToken || photo.UploadedBy is not null || task.CompletionPayload is null)
        {
            return false;
        }

        var author = await attachmentRepository.GetSubmittedPhotoWorkerIdAsync(photo.Id, task.Id, ct);
        if (author is null || author == Guid.Empty)
        {
            return false;
        }

        bool Matches(TaskCompletionRecord report) =>
            report.CompletedByWorkerId == author && report.PhotoAttachmentIds.Contains(photo.Id);

        return (task.CurrentCompletion is { } current && Matches(current)) || task.CompletionHistory.Any(Matches);
    }
}
