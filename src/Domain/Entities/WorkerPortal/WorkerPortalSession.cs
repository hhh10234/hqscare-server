using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class WorkerPortalSession : BaseEntity
{
    public const int MaxReceiptLength = 128;
    public const int MaxKidLength = 64;
    public const int MaxEpochLength = 64;
    public const int MaxRevocationReasonLength = 100;

    private WorkerPortalSession()
    {
    }

    private WorkerPortalSession(
        Guid id,
        Guid careTaskId,
        Guid? workerId,
        Guid? careTaskWorkerId,
        WorkerPortalPurpose purpose,
        int invitationGeneration,
        string restoreEpoch,
        WorkerSessionState state,
        string? admissionReceiptId,
        string issuedKid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset notBeforeAt,
        DateTimeOffset expiresAt,
        Guid? outcomeTargetId = null)
        : base(id)
    {
        CareTaskId = careTaskId;
        WorkerId = workerId;
        CareTaskWorkerId = careTaskWorkerId;
        Purpose = purpose;
        InvitationGeneration = invitationGeneration;
        RestoreEpoch = restoreEpoch;
        State = state;
        AdmissionReceiptId = admissionReceiptId;
        IssuedKid = issuedKid;
        Jti = jti;
        IssuedAt = issuedAt;
        NotBeforeAt = notBeforeAt;
        ExpiresAt = expiresAt;
        OutcomeTargetId = outcomeTargetId;
    }

    public Guid CareTaskId { get; private set; }

    public Guid? WorkerId { get; private set; }

    public Guid? CareTaskWorkerId { get; private set; }

    public WorkerPortalPurpose Purpose { get; private set; }

    public int InvitationGeneration { get; private set; }

    public string RestoreEpoch { get; private set; } = string.Empty;

    public WorkerSessionState State { get; private set; }

    public WorkerAttemptMode? AttemptMode { get; private set; }

    public string? CanonicalName { get; private set; }

    public string? CanonicalPhoneNumber { get; private set; }

    public DateTimeOffset? IntentRedactedAt { get; private set; }

    public string? AdmissionReceiptId { get; private set; }

    public string IssuedKid { get; private set; } = string.Empty;

    public Guid Jti { get; private set; }

    public DateTimeOffset IssuedAt { get; private set; }

    public DateTimeOffset NotBeforeAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? ConsumedAt { get; private set; }

    public WorkerOutcomeKind? OutcomeKind { get; private set; }

    public Guid? OutcomeTargetId { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? RevocationReason { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static WorkerPortalSession CreateWorkerJoin(
        Guid id,
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        string admissionReceiptId,
        string issuedKid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        return new WorkerPortalSession(
            id,
            careTaskId,
            workerId: null,
            careTaskWorkerId: null,
            WorkerPortalPurpose.WorkerJoin,
            invitationGeneration,
            restoreEpoch,
            WorkerSessionState.Active,
            admissionReceiptId,
            issuedKid,
            jti,
            issuedAt,
            issuedAt,
            expiresAt);
    }

    public static WorkerPortalSession CreateWorkerRecovery(
        Guid id,
        Guid careTaskId,
        Guid requestId,
        int invitationGeneration,
        string restoreEpoch,
        string issuedKid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        return new WorkerPortalSession(
            id,
            careTaskId,
            workerId: null,
            careTaskWorkerId: null,
            WorkerPortalPurpose.WorkerRecovery,
            invitationGeneration,
            restoreEpoch,
            WorkerSessionState.Active,
            admissionReceiptId: null,
            issuedKid,
            jti,
            issuedAt,
            issuedAt,
            expiresAt,
            outcomeTargetId: requestId);
    }

    public static WorkerPortalSession CreateWorkerTask(
        Guid id,
        Guid careTaskId,
        Guid workerId,
        Guid careTaskWorkerId,
        int invitationGeneration,
        string restoreEpoch,
        string issuedKid,
        Guid jti,
        DateTimeOffset issuedAt,
        DateTimeOffset expiresAt)
    {
        return new WorkerPortalSession(
            id,
            careTaskId,
            workerId,
            careTaskWorkerId,
            WorkerPortalPurpose.WorkerTask,
            invitationGeneration,
            restoreEpoch,
            WorkerSessionState.Active,
            admissionReceiptId: null,
            issuedKid,
            jti,
            issuedAt,
            issuedAt,
            expiresAt);
    }

    public void RecordAttemptIntent(WorkerAttemptMode mode, string canonicalName, string canonicalPhoneNumber)
    {
        AttemptMode = mode;
        CanonicalName = canonicalName;
        CanonicalPhoneNumber = canonicalPhoneNumber;
    }

    public void MarkConsumedSession(Guid workerTaskSessionId, DateTimeOffset consumedAt)
    {
        State = WorkerSessionState.Consumed;
        ConsumedAt = consumedAt;
        OutcomeKind = WorkerOutcomeKind.SessionCommitted;
        OutcomeTargetId = workerTaskSessionId;
    }

    public void MarkConsumedRecovery(Guid requestId, DateTimeOffset consumedAt)
    {
        State = WorkerSessionState.Consumed;
        ConsumedAt = consumedAt;
        OutcomeKind = WorkerOutcomeKind.RecoveryPending;
        OutcomeTargetId = requestId;
    }

    public void RedactAttemptIntent(DateTimeOffset utcNow)
    {
        CanonicalName = null;
        CanonicalPhoneNumber = null;
        IntentRedactedAt = utcNow;
    }

    public void Revoke(DateTimeOffset utcNow, string reason)
    {
        State = WorkerSessionState.Revoked;
        RevokedAt = utcNow;
        RevocationReason = reason;
    }

    public void Invalidate(DateTimeOffset utcNow, string reason)
    {
        State = WorkerSessionState.Invalidated;
        RevokedAt ??= utcNow;
        RevocationReason ??= reason;
        CanonicalName = null;
        CanonicalPhoneNumber = null;
        IntentRedactedAt ??= utcNow;
    }

    public void InvalidateForRestore(DateTimeOffset utcNow)
    {
        Invalidate(utcNow, "RestoreEpoch");
    }
}
