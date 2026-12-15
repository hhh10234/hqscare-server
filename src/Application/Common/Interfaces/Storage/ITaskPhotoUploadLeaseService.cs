using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Common.Interfaces;

/// <summary>
/// Result returned when acquiring or replaying a photo upload reservation lease (SPEC §5.2 DATA-03).
/// </summary>
public sealed record UploadLeaseResult(
    Guid ReservationId,
    Guid LeaseToken,
    Guid AttemptKey,
    string StorageKey,
    bool IsReplayPending,
    DateTimeOffset? ExpiresAt = null);

/// <summary>
/// Result returned after atomically finalizing an uploaded photo and committing its Attachment record.
/// </summary>
public sealed record FinalizeUploadResult(
    Guid AttachmentId,
    string FileUrl,
    long FileSize);

/// <summary>
/// Server-side resolution outcome for an ambiguous or commit-unknown upload lease acquire attempt (DATA-07).
/// </summary>
public sealed record UploadAttemptResolution(
    bool Found,
    Guid? ReservationId,
    Guid? LeaseToken,
    UploadReservationStatus? Status,
    Guid? AttachmentId);

/// <summary>
/// Coordinates transactional reservation leases, accounting ledgers, commit-unknown recovery,
/// idempotent replay verification, and orphan cleanup for care task completion photos.
/// </summary>
public interface ITaskPhotoUploadLeaseService
{
    /// <summary>
    /// Acquires a bounded reservation lease under two-tier serialization (Global -&gt; Task)
    /// enforcing physical telemetry, per-task staging, logical volume, and UTC daily ingestion gates.
    /// </summary>
    Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        long worstCaseBytes,
        CancellationToken ct = default);

    /// <summary>
    /// Idempotently reconciles actual validated blob size and SHA-256 hash onto an active reservation,
    /// refunding the unused delta against <c>OutstandingWriterLiabilityBytes</c> once without altering daily ingestion.
    /// </summary>
    Task<Result> ReconcileActualSizeAsync(
        Guid reservationId,
        Guid leaseToken,
        long actualBytes,
        string sha256Hex,
        CancellationToken ct = default);

    /// <summary>
    /// Atomically transitions a valid unclaimed reservation to Committed/Allocated and creates its <c>Attachment</c>.
    /// </summary>
    Task<Result<FinalizeUploadResult>> FinalizeUploadAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default);

    /// <summary>
    /// Resolves whether a commit-unknown acquire attempt committed on SQL Server using a fresh DbContext.
    /// </summary>
    Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        CancellationToken ct = default);

    /// <summary>
    /// Resolves or safely retries a commit-unknown finalization attempt without duplicating attachments or quotas.
    /// </summary>
    Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default);

    /// <summary>
    /// Verifies SHA-256 payload identity for a committed/referenced idempotency replay before returning 200 or 422.
    /// </summary>
    Task<Result<Guid>> VerifyIdempotentReplayAsync(
        Guid taskId,
        Guid ownerId,
        string idempotencyKey,
        string sha256Hex,
        CancellationToken ct = default);

    /// <summary>
    /// Atomically transitions submitted attachments from Committed to Referenced during task completion.
    /// </summary>
    Task<Result> MarkAttachmentsReferencedAsync(
        Guid taskId,
        Guid ownerId,
        IReadOnlyCollection<Guid> attachmentIds,
        CancellationToken ct = default);

    /// <summary>
    /// Evaluates an expired unfinalized reservation through writer termination fencing,
    /// retaining outstanding liability indefinitely if termination is ambiguous (DATA-06, ERR-33).
    /// </summary>
    Task<Result> EvaluateExpiredUnfinalizedAsync(
        Guid reservationId,
        CancellationToken ct = default);

    /// <summary>
    /// Claims expired unreferenced reservations past the quarantine window for background purge
    /// or takes over stale claims past the claim timeout (DATA-05).
    /// </summary>
    Task<int> ClaimExpiredForCleanupAsync(
        Guid taskId,
        Guid workerClaimToken,
        CancellationToken ct = default);

    /// <summary>
    /// Executes physical blob deletion outside any open SQL transaction and refunds logical quota
    /// exact-once under CAS claim token verification (DATA-04, DATA-05).
    /// </summary>
    Task<Result<bool>> ExecuteCleanupPurgeAndRefundAsync(
        Guid reservationId,
        Guid workerClaimToken,
        CancellationToken ct = default);
}
