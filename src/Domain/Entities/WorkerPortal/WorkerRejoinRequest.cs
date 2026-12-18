using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class WorkerRejoinRequest : BaseEntity
{
    private WorkerRejoinRequest()
    {
    }

    private WorkerRejoinRequest(
        Guid id,
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        Guid requesterBootstrapSid,
        WorkerSeatClass seatClass,
        Guid? reservationId,
        string requestedName,
        string requestedPhone,
        string issuedRecoveryKid,
        Guid recoveryJti,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
        : base(id)
    {
        CareTaskId = careTaskId;
        InvitationGeneration = invitationGeneration;
        RestoreEpoch = restoreEpoch;
        RequesterBootstrapSid = requesterBootstrapSid;
        SeatClass = seatClass;
        ReservationId = reservationId;
        RequestedName = requestedName;
        RequestedPhone = requestedPhone;
        State = WorkerRejoinRequestState.Pending;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        IssuedRecoveryKid = issuedRecoveryKid;
        RecoveryJti = recoveryJti;
        RecoveryExpiresAt = expiresAt;
    }

    public Guid CareTaskId { get; private set; }

    public int InvitationGeneration { get; private set; }

    public string RestoreEpoch { get; private set; } = string.Empty;

    public Guid RequesterBootstrapSid { get; private set; }

    public WorkerSeatClass SeatClass { get; private set; }

    public Guid? ReservationId { get; private set; }

    public string? RequestedName { get; private set; }

    public string? RequestedPhone { get; private set; }

    public Guid? SelectedWorkerId { get; private set; }

    public WorkerRejoinRequestState State { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid? DecidedByUserId { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    public DateTimeOffset? EffectiveTerminalAt { get; private set; }

    public DateTimeOffset? PiiDeleteDueAt { get; private set; }

    public DateTimeOffset? PiiRedactedAt { get; private set; }

    public Guid? RedeemedSessionId { get; private set; }

    public Guid? RecoverySessionId { get; private set; }

    public string IssuedRecoveryKid { get; private set; } = string.Empty;

    public Guid RecoveryJti { get; private set; }

    public DateTimeOffset RecoveryExpiresAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static WorkerRejoinRequest Create(
        Guid id,
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        Guid requesterBootstrapSid,
        WorkerSeatClass seatClass,
        Guid? reservationId,
        string requestedName,
        string requestedPhone,
        string issuedRecoveryKid,
        Guid recoveryJti,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        return new WorkerRejoinRequest(
            id,
            careTaskId,
            invitationGeneration,
            restoreEpoch,
            requesterBootstrapSid,
            seatClass,
            reservationId,
            requestedName,
            requestedPhone,
            issuedRecoveryKid,
            recoveryJti,
            createdAt,
            expiresAt);
    }

    public void AttachRecoverySession(Guid recoverySessionId)
    {
        RecoverySessionId = recoverySessionId;
    }

    public void Approve(Guid selectedWorkerId, Guid decidedByUserId, DateTimeOffset decidedAt)
    {
        SelectedWorkerId = selectedWorkerId;
        DecidedByUserId = decidedByUserId;
        DecidedAt = decidedAt;
        State = WorkerRejoinRequestState.Approved;
    }

    public void Deny(Guid decidedByUserId, DateTimeOffset deniedAt)
    {
        DecidedByUserId = decidedByUserId;
        DecidedAt = deniedAt;
        State = WorkerRejoinRequestState.Denied;
        EffectiveTerminalAt = deniedAt;
        PiiDeleteDueAt = deniedAt.AddDays(7);
    }

    public void Redeem(Guid redeemedSessionId, DateTimeOffset redeemedAt)
    {
        State = WorkerRejoinRequestState.Redeemed;
        RedeemedSessionId = redeemedSessionId;
        EffectiveTerminalAt = redeemedAt;
        PiiDeleteDueAt = redeemedAt.AddDays(7);
    }

    public void MarkExpired(DateTimeOffset utcNow)
    {
        State = WorkerRejoinRequestState.Expired;
        var terminalAt = ExpiresAt <= utcNow ? ExpiresAt : utcNow;
        EffectiveTerminalAt ??= terminalAt;
        PiiDeleteDueAt ??= EffectiveTerminalAt.Value.AddDays(7);
    }

    public void Invalidate(DateTimeOffset utcNow)
    {
        State = WorkerRejoinRequestState.Invalidated;
        EffectiveTerminalAt ??= utcNow;
        PiiDeleteDueAt ??= EffectiveTerminalAt.Value.AddDays(7);
    }

    public void RedactPii(DateTimeOffset utcNow)
    {
        RequestedName = null;
        RequestedPhone = null;
        PiiRedactedAt = utcNow;
    }

    public void InvalidateAndRedactForRestore(DateTimeOffset utcNow)
    {
        State = WorkerRejoinRequestState.Invalidated;
        EffectiveTerminalAt ??= utcNow;
        PiiDeleteDueAt ??= utcNow;
        RequestedName = null;
        RequestedPhone = null;
        PiiRedactedAt ??= utcNow;
    }
}
