using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public sealed record ProjectionPhotoProvenanceInput(
    Guid TaskId,
    Guid PhotoId,
    CompletionPhotoProvenanceKind? ProvenanceKind,
    bool HasConflictingOriginTags,
    Guid? SourceWorkerSessionId,
    int? SourceInvitationGeneration,
    Guid? SourceOwnerUserId,
    string? AttachmentEntityType,
    Guid AttachmentEntityId,
    FileType AttachmentFileType,
    DocumentKind AttachmentDocumentKind,
    ActorType AttachmentActorType,
    bool HasAuthoritativeProof);

public sealed record ProjectionPhotoProvenanceDecision(
    Guid PhotoId,
    CompletionPhotoProvenanceKind ProvenanceKind,
    Guid? SourceWorkerSessionId,
    Guid? SourceOwnerUserId,
    string DownloadUrl);

public static class WorkerProjectionPhotoProvenancePolicy
{
    public static Result<ProjectionPhotoProvenanceDecision> Evaluate(ProjectionPhotoProvenanceInput input)
    {
        if (input is null
            || input.TaskId == Guid.Empty
            || input.PhotoId == Guid.Empty
            || input.HasConflictingOriginTags
            || !input.HasAuthoritativeProof
            || !string.Equals(input.AttachmentEntityType, "CareTask", StringComparison.Ordinal)
            || input.AttachmentEntityId != input.TaskId
            || input.AttachmentFileType != FileType.Photo
            || input.AttachmentDocumentKind != DocumentKind.CompletionPhoto)
        {
            return Result.Failure<ProjectionPhotoProvenanceDecision>(WorkerPortalErrors.ProjectionUnavailable);
        }

        var downloadUrl = $"/api/worker-portal/tasks/{input.TaskId}/photos/{input.PhotoId}";

        return input.ProvenanceKind switch
        {
            CompletionPhotoProvenanceKind.WorkerSession
                when input.AttachmentActorType == ActorType.WorkerToken
                    && input.SourceWorkerSessionId is { } workerSessionId
                    && workerSessionId != Guid.Empty
                    && !input.SourceOwnerUserId.HasValue
                    && (input.SourceInvitationGeneration is null || input.SourceInvitationGeneration.Value > 0)
                => Result.Success(new ProjectionPhotoProvenanceDecision(
                    input.PhotoId,
                    CompletionPhotoProvenanceKind.WorkerSession,
                    workerSessionId,
                    null,
                    downloadUrl)),

            CompletionPhotoProvenanceKind.OwnerOrigin
                when input.AttachmentActorType == ActorType.User
                    && input.SourceOwnerUserId is { } ownerUserId
                    && ownerUserId != Guid.Empty
                    && !input.SourceWorkerSessionId.HasValue
                    && !input.SourceInvitationGeneration.HasValue
                => Result.Success(new ProjectionPhotoProvenanceDecision(
                    input.PhotoId,
                    CompletionPhotoProvenanceKind.OwnerOrigin,
                    null,
                    ownerUserId,
                    downloadUrl)),

            _ => Result.Failure<ProjectionPhotoProvenanceDecision>(WorkerPortalErrors.ProjectionUnavailable)
        };
    }
}
