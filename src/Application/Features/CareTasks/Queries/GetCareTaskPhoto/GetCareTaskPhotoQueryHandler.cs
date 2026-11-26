using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.CareTasks.Queries.GetCareTaskPhoto;

internal sealed class GetCareTaskPhotoQueryHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IAttachmentRepository attachmentRepository,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    ILogger<GetCareTaskPhotoQueryHandler> logger)
    : IRequestHandler<GetCareTaskPhotoQuery, Result<CareTaskPhotoStreamDto>>
{
    public async Task<Result<CareTaskPhotoStreamDto>> Handle(
        GetCareTaskPhotoQuery request,
        CancellationToken ct)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, ct);
        if (task is null)
        {
            return Result.Failure<CareTaskPhotoStreamDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CareTaskPhotoStreamDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        var attachment = await attachmentRepository.GetByIdAndTaskIdAsync(request.PhotoId, request.TaskId, ct);
        if (attachment is null)
        {
            return Result.Failure<CareTaskPhotoStreamDto>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (attachment.EntityType != "CareTask" ||
            attachment.EntityId != request.TaskId ||
            attachment.FileType != FileType.Photo ||
            attachment.DocumentKind != DocumentKind.CompletionPhoto ||
            attachment.ActorType != ActorType.User)
        {
            return Result.Failure<CareTaskPhotoStreamDto>(CareTaskErrors.NotFound(request.TaskId));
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
                return Result.Failure<CareTaskPhotoStreamDto>(CareTaskErrors.NotFound(request.TaskId));
            }
            catch (IOException ex)
            {
                logger.LogError(
                    "Storage outage occurred for Task {TaskId}, Photo {PhotoId}. ErrorType: {ErrorType}",
                    request.TaskId,
                    request.PhotoId,
                    ex.GetType().Name);
                return Result.Failure<CareTaskPhotoStreamDto>(StorageErrors.BlobUnavailable);
            }

            ct.ThrowIfCancellationRequested();

            var dto = new CareTaskPhotoStreamDto(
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
}
