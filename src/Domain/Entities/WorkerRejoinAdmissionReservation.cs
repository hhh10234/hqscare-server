using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class WorkerRejoinAdmissionReservation : BaseEntity
{
    private WorkerRejoinAdmissionReservation()
    {
    }

    private WorkerRejoinAdmissionReservation(
        Guid id,
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        Guid bootstrapSessionId,
        string admissionReceiptId,
        WorkerReservationState state,
        Guid createdByUserId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
        : base(id)
    {
        CareTaskId = careTaskId;
        InvitationGeneration = invitationGeneration;
        RestoreEpoch = restoreEpoch;
        BootstrapSessionId = bootstrapSessionId;
        AdmissionReceiptId = admissionReceiptId;
        State = state;
        CreatedByUserId = createdByUserId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    public Guid CareTaskId { get; private set; }

    public int InvitationGeneration { get; private set; }

    public string RestoreEpoch { get; private set; } = string.Empty;

    public Guid BootstrapSessionId { get; private set; }

    public string AdmissionReceiptId { get; private set; } = string.Empty;

    public WorkerReservationState State { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public Guid? ConsumedRequestId { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static WorkerRejoinAdmissionReservation Create(
        Guid id,
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        Guid bootstrapSessionId,
        string admissionReceiptId,
        Guid createdByUserId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        return new WorkerRejoinAdmissionReservation(
            id,
            careTaskId,
            invitationGeneration,
            restoreEpoch,
            bootstrapSessionId,
            admissionReceiptId,
            WorkerReservationState.Reserved,
            createdByUserId,
            createdAt,
            expiresAt);
    }

    public void Consume(Guid requestId)
    {
        State = WorkerReservationState.Consumed;
        ConsumedRequestId = requestId;
    }

    public void MarkExpired()
    {
        State = WorkerReservationState.Expired;
    }

    public void Invalidate()
    {
        State = WorkerReservationState.Invalidated;
    }

    public void InvalidateForRestore()
    {
        State = WorkerReservationState.Invalidated;
    }
}
