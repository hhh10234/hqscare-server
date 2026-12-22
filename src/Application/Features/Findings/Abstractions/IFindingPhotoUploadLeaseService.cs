using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Application.Features.Findings;

/// <summary>
/// Manages upload reservation leases, quota accounting, idempotent replay checks, commit-unknown recovery,
/// and transactional Attachment/ChangeHistory finalization for UC-064 Finding photos.
/// </summary>
public interface IFindingPhotoUploadLeaseService
{
    Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
        Guid orchardId,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        long worstCaseBytes,
        CancellationToken ct = default);

    Task<Result> ReconcileActualSizeAsync(
        Guid reservationId,
        Guid leaseToken,
        long actualBytes,
        string sha256Hex,
        CancellationToken ct = default);

    Task<Result<FinalizeUploadResult>> FinalizeUploadAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default);

    Task<bool> FailOrReleaseLeaseAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
        UploadReservationStatus terminalStatus = UploadReservationStatus.Cancelled,
        CancellationToken ct = default);

    Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        CancellationToken ct = default);

    Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default);

    Task<Result<Guid>> VerifyIdempotentReplayAsync(
        Guid findingId,
        Guid ownerId,
        string idempotencyKey,
        string sha256Hex,
        CancellationToken ct = default);
}
