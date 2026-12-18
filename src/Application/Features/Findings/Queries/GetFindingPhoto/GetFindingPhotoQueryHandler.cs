using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingPhoto;

internal sealed class GetFindingPhotoQueryHandler(
    IOrchardQueries orchardQueries,
    IFindingRepository findingRepository,
    IAttachmentRepository attachmentRepository,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    ILogger<GetFindingPhotoQueryHandler> logger)
    : IRequestHandler<GetFindingPhotoQuery, Result<FindingPhotoStreamResponse>>
{
    private const string FindingEntityType = "Finding";

    public async Task<Result<FindingPhotoStreamResponse>> Handle(
        GetFindingPhotoQuery request,
        CancellationToken ct)
    {
        if (!await orchardQueries.OrchardBelongsToOwnerAsync(request.OrchardId, currentUser.Id, ct))
        {
            return Result.Failure<FindingPhotoStreamResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var finding = await findingRepository.GetByIdAsync(request.FindingId, ct);
        if (finding is null || finding.MemberOrchardId != request.OrchardId)
        {
            return Result.Failure<FindingPhotoStreamResponse>(FindingErrors.NotFound(request.FindingId));
        }

        var attachment = await attachmentRepository.GetByIdAndEntityAsync(
            request.PhotoId,
            FindingEntityType,
            request.FindingId,
            DocumentKind.FindingPhoto,
            ct);

        if (attachment is null ||
            attachment.EntityType != FindingEntityType ||
            attachment.EntityId != request.FindingId ||
            attachment.FileType != FileType.Photo ||
            attachment.DocumentKind != DocumentKind.FindingPhoto ||
            attachment.ActorType != ActorType.User)
        {
            return Result.Failure<FindingPhotoStreamResponse>(FindingErrors.PhotoNotFound(request.PhotoId));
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
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning(
                        "Physical blob not found for Finding {FindingId}, Photo {PhotoId}.",
                        request.FindingId,
                        request.PhotoId);
                }

                return Result.Failure<FindingPhotoStreamResponse>(FindingErrors.PhotoNotFound(request.PhotoId));
            }
            catch (IOException ex)
            {
                if (logger.IsEnabled(LogLevel.Error))
                {
                    logger.LogError(
                        "Storage outage occurred for Finding {FindingId}, Photo {PhotoId}. ErrorType: {ErrorType}.",
                        request.FindingId,
                        request.PhotoId,
                        ex.GetType().Name);
                }

                return Result.Failure<FindingPhotoStreamResponse>(StorageErrors.BlobUnavailable);
            }

            ct.ThrowIfCancellationRequested();

            var dto = new FindingPhotoStreamResponse(
                stream,
                attachment.ContentType,
                attachment.FileName,
                attachment.FileSize);

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Private finding photo stream granted for Finding {FindingId}, Photo {PhotoId} by Owner {OwnerId}.",
                    request.FindingId,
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
