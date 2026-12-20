using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using HQSCare.Application.Features.WorkerPortal.Validation;

namespace HQSCare.Application.Features.WorkerPortal.Commands.CompleteWorkerTask;

internal sealed class CompleteWorkerTaskCommandHandler(
    IWorkerTaskCompletionCoordinator completionCoordinator,
    IFileStorage fileStorage,
    ICurrentUser currentUser)
    : IRequestHandler<CompleteWorkerTaskCommand, Result<WorkerCompleteTaskResponse>>
{
    public async Task<Result<WorkerCompleteTaskResponse>> Handle(
        CompleteWorkerTaskCommand request,
        CancellationToken ct)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(WorkerPortalErrors.CredentialRejected);
        }

        if (workerActor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var expectedRowVersion))
        {
            return Result.Failure<WorkerCompleteTaskResponse>(
                Error.Validation(CareTaskValidationCodes.RowVersionInvalidFormat, "Row version format is invalid."));
        }

        var photoIds = request.PhotoAttachmentIds;
        if (photoIds is null || photoIds.Count == 0)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(
                Error.Validation(CareTaskValidationCodes.PhotoAttachmentIdsRequired, "Photo attachment IDs are required."));
        }

        if (photoIds.Any(id => id == Guid.Empty))
        {
            return Result.Failure<WorkerCompleteTaskResponse>(
                Error.Validation(WorkerPortalValidationCodes.PhotoAttachmentIdsInvalidItem, "Photo attachment identifier cannot be empty."));
        }

        if (photoIds.Count > 10)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(
                Error.Validation(CareTaskValidationCodes.PhotoAttachmentIdsExceedsLimit, "At most 10 photo attachments can be submitted."));
        }

        if (photoIds.Distinct().Count() != photoIds.Count)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(
                Error.Validation(WorkerPortalValidationCodes.PhotoAttachmentIdsDuplicate, "Duplicate photo attachment IDs are not allowed."));
        }

        var normalizedNotes = string.IsNullOrWhiteSpace(request.CompletionNotes)
            ? null
            : request.CompletionNotes.Trim();

        var preflightResult = await completionCoordinator.PreflightQueryCandidatePhotosAsync(
            workerActor,
            photoIds,
            expectedRowVersion,
            ct);
        if (preflightResult.IsFailure)
        {
            return Result.Failure<WorkerCompleteTaskResponse>(preflightResult.Error);
        }

        foreach (var candidate in preflightResult.Value)
        {
            bool exists;
            try
            {
                exists = await fileStorage.ExistsAsync(candidate.StorageKey, ct);
            }
            catch (Exception ex) when (IsTransientStorageException(ex))
            {
                return Result.Failure<WorkerCompleteTaskResponse>(StorageErrors.BlobUnavailable);
            }

            if (!exists)
            {
                return Result.Failure<WorkerCompleteTaskResponse>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
            }
        }

        return await completionCoordinator.ExecuteAtomicCompletionAsync(
            workerActor,
            photoIds,
            normalizedNotes,
            expectedRowVersion,
            ct);
    }

    private static bool IsTransientStorageException(Exception ex)
        => ex is IOException or TimeoutException or HttpRequestException
           || ex.InnerException is IOException or TimeoutException or HttpRequestException;
}
