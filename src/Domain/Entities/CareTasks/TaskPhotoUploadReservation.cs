using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

/// <summary>
/// Authoritative lease and accounting ledger record for an out-of-process care task photo upload
/// (SPEC §5.2 DATA-01..07, §6, and Worker Portal partitioned idempotency).
/// </summary>
public sealed class TaskPhotoUploadReservation : BaseEntity
{
    public const int MaxIdempotencyKeyLength = 64;
    public const int MaxPayloadHashLength = 64;
    public const int MaxStorageKeyLength = 500;

    private TaskPhotoUploadReservation()
    {
    }

    private TaskPhotoUploadReservation(
        Guid id,
        Guid taskId,
        Guid currentUserOwnerId,
        ActorType actorType,
        Guid? workerSessionId,
        int? invitationGeneration,
        string? idempotencyKey,
        string? payloadHash,
        UploadReservationStatus status,
        ChargeAccountingState chargeState,
        Guid? attachmentId,
        string storageKey,
        long reservedBytes,
        long? fileSize,
        Guid attemptKey,
        Guid leaseToken,
        DateTimeOffset reservedAt,
        DateTimeOffset expiresAt)
        : base(id)
    {
        TaskId = taskId;
        CurrentUserOwnerId = currentUserOwnerId;
        ActorType = actorType;
        WorkerSessionId = workerSessionId;
        InvitationGeneration = invitationGeneration;
        IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        PayloadHash = string.IsNullOrWhiteSpace(payloadHash) ? null : payloadHash.Trim();
        Status = status;
        ChargeState = chargeState;
        AttachmentId = attachmentId;
        StorageKey = storageKey.Trim();
        ReservedBytes = reservedBytes;
        FileSize = fileSize;
        AttemptKey = attemptKey;
        LeaseToken = leaseToken;
        ReservedAt = reservedAt;
        ExpiresAt = expiresAt;
    }

    public Guid TaskId { get; private set; }

    public Guid CurrentUserOwnerId { get; private set; }

    public ActorType ActorType { get; private set; } = ActorType.User;

    public Guid? WorkerSessionId { get; private set; }

    public int? InvitationGeneration { get; private set; }

    public string? IdempotencyKey { get; private set; }

    public string? PayloadHash { get; private set; }

    public UploadReservationStatus Status { get; private set; }

    public ChargeAccountingState ChargeState { get; private set; }

    public Guid? AttachmentId { get; private set; }

    public string StorageKey { get; private set; } = string.Empty;

    public long ReservedBytes { get; private set; }

    public long? FileSize { get; private set; }

    public Guid AttemptKey { get; private set; }

    public Guid LeaseToken { get; private set; }

    public DateTimeOffset ReservedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? PurgeClaimedAt { get; private set; }

    public Guid? PurgeClaimToken { get; private set; }

    public DateTimeOffset? PurgeCompletedAt { get; private set; }

    public DateTimeOffset? ReferencedAt { get; private set; }

    public bool RequiresManualReconciliation { get; private set; }

    public static TaskPhotoUploadReservation CreateReserved(
        Guid taskId,
        Guid currentUserOwnerId,
        string? idempotencyKey,
        string storageKey,
        long reservedBytes,
        Guid attemptKey,
        Guid leaseToken,
        DateTimeOffset reservedAt,
        DateTimeOffset expiresAt,
        ActorType actorType = ActorType.User,
        Guid? workerSessionId = null,
        int? invitationGeneration = null)
    {
        if (taskId == Guid.Empty)
        {
            throw new ArgumentException("Task identifier cannot be empty Guid.", nameof(taskId));
        }

        if (currentUserOwnerId == Guid.Empty)
        {
            throw new ArgumentException("Owner identifier cannot be empty Guid.", nameof(currentUserOwnerId));
        }

        if (attemptKey == Guid.Empty)
        {
            throw new ArgumentException("AttemptKey cannot be empty Guid.", nameof(attemptKey));
        }

        if (leaseToken == Guid.Empty)
        {
            throw new ArgumentException("LeaseToken cannot be empty Guid.", nameof(leaseToken));
        }

        if (actorType == ActorType.WorkerToken
            && (!workerSessionId.HasValue || workerSessionId.Value == Guid.Empty || !invitationGeneration.HasValue || invitationGeneration.Value <= 0))
        {
            throw new ArgumentException("WorkerToken reservations require valid WorkerSessionId and InvitationGeneration.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(storageKey);

        var normalizedKey = storageKey.Trim();
        if (normalizedKey.Length > MaxStorageKeyLength)
        {
            throw new ArgumentException($"StorageKey cannot exceed {MaxStorageKeyLength} characters.", nameof(storageKey));
        }

        string? normalizedIdempotencyKey = null;
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            normalizedIdempotencyKey = idempotencyKey.Trim();
            if (normalizedIdempotencyKey.Length > MaxIdempotencyKeyLength)
            {
                throw new ArgumentException($"IdempotencyKey cannot exceed {MaxIdempotencyKeyLength} characters.", nameof(idempotencyKey));
            }
        }

        if (reservedBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(reservedBytes), "ReservedBytes must be greater than zero.");
        }

        if (expiresAt <= reservedAt)
        {
            throw new ArgumentException("ExpiresAt must be later than ReservedAt.", nameof(expiresAt));
        }

        return new TaskPhotoUploadReservation(
            Guid.NewGuid(),
            taskId,
            currentUserOwnerId,
            actorType,
            workerSessionId,
            invitationGeneration,
            normalizedIdempotencyKey,
            payloadHash: null,
            UploadReservationStatus.Reserved,
            ChargeAccountingState.Outstanding,
            attachmentId: null,
            normalizedKey,
            reservedBytes,
            fileSize: null,
            attemptKey,
            leaseToken,
            reservedAt,
            expiresAt);
    }

    public void MarkCommitted(Guid attachmentId, string payloadHash, long fileSize)
    {
        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException("AttachmentId cannot be empty.", nameof(attachmentId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(payloadHash);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fileSize);

        Status = UploadReservationStatus.Committed;
        ChargeState = ChargeAccountingState.Allocated;
        AttachmentId = attachmentId;
        PayloadHash = payloadHash.Trim();
        FileSize = fileSize;
    }

    public void MarkReferenced(DateTimeOffset referencedAt)
    {
        Status = UploadReservationStatus.Referenced;
        ReferencedAt = referencedAt;
    }

    public void CancelOrExpire(
        UploadReservationStatus terminalStatus,
        ChargeAccountingState chargeState,
        bool requiresManualReconciliation = false)
    {
        Status = terminalStatus;
        ChargeState = chargeState;
        RequiresManualReconciliation = requiresManualReconciliation;
    }
}
