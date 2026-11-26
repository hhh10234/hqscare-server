using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Common.Interfaces;

public sealed record WorkerUploadLeaseRequest(
    Guid TaskId,
    Guid WorkerId,
    Guid WorkerSessionId,
    int InvitationGeneration,
    long ReservedBytes,
    string? IdempotencyKey,
    Guid AttemptKey);

public sealed record WorkerUploadLeaseOutcome(
    Guid ReservationId,
    Guid LeaseToken,
    Guid AttemptKey,
    string StorageKey,
    bool IsCommittedReplay,
    Guid? ExistingAttachmentId,
    string? ExistingSha256Hex,
    DateTimeOffset ExpiresAt,
    WorkerAttachmentDto? ExistingAttachment = null);

public sealed record WorkerPhotoFinalizeRequest(
    Guid ReservationId,
    Guid LeaseToken,
    Guid TaskId,
    Guid WorkerId,
    Guid WorkerSessionId,
    int InvitationGeneration,
    string StorageKey,
    string FileName,
    string ContentType,
    long FileSize,
    int Width,
    int Height,
    string Sha256Hex,
    string DownloadUrl);

public sealed record WorkerPhotoFinalizeOutcome(
    WorkerAttachmentDto Attachment,
    bool IsIdempotentReplay);

public interface IWorkerPhotoUploadCoordinator
{
    Task<Result<WorkerUploadLeaseOutcome>> AcquireWorkerUploadLeaseAsync(
        WorkerUploadLeaseRequest request,
        CancellationToken ct = default);

    Task<Result<WorkerPhotoFinalizeOutcome>> FinalizeWorkerUploadAsync(
        WorkerPhotoFinalizeRequest request,
        CancellationToken ct = default);

    Task<Result> AbortOrFenceWorkerUploadAsync(
        Guid reservationId,
        Guid leaseToken,
        CancellationToken ct = default);
}

public sealed record WorkerPhotoClaimCandidate(
    Guid PhotoId,
    string StorageKey,
    string FileName,
    string ContentType,
    long FileSize,
    DateTimeOffset UploadedAt);

public interface IWorkerTaskCompletionCoordinator
{
    Task<Result<IReadOnlyList<WorkerPhotoClaimCandidate>>> PreflightQueryCandidatePhotosAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        byte[] expectedRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompleteTaskResponseDto>> ExecuteAtomicCompletionAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        string? normalizedCompletionNotes,
        byte[] expectedRowVersion,
        CancellationToken ct = default);
}

public sealed record WorkerAuthorizedPhotoTarget(
    Guid PhotoId,
    string StorageKey,
    string FileName,
    string ContentType);

public interface IWorkerPhotoReadAuthorizer
{
    Task<Result<WorkerAuthorizedPhotoTarget>> AuthorizePrivatePhotoReadAsync(
        WorkerTaskActorContext actor,
        Guid photoId,
        CancellationToken ct = default);
}
