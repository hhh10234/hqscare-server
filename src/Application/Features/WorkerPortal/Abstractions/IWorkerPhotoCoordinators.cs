using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Security;

namespace HQSCare.Application.Features.WorkerPortal;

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
    WorkerAttachmentResponse? ExistingAttachment = null);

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
    WorkerAttachmentResponse Attachment,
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

    Task<Result<WorkerCompleteTaskResponse>> ExecuteAtomicCompletionAsync(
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
