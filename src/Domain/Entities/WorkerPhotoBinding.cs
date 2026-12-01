namespace HQSCare.Domain.Entities;

/// <summary>
/// Authoritative Worker provenance binding associating an uploaded photo <see cref="Attachment"/>
/// with the exact <see cref="CareTask"/>, <see cref="Worker"/>, <see cref="WorkerPortalSession"/>,
/// and invitation generation that staged it (SPEC §5.1).
/// </summary>
public sealed class WorkerPhotoBinding
{
    private WorkerPhotoBinding()
    {
    }

    private WorkerPhotoBinding(
        Guid attachmentId,
        Guid careTaskId,
        Guid workerId,
        Guid workerSessionId,
        int invitationGeneration,
        DateTimeOffset createdAt)
    {
        AttachmentId = attachmentId;
        CareTaskId = careTaskId;
        WorkerId = workerId;
        WorkerSessionId = workerSessionId;
        InvitationGeneration = invitationGeneration;
        CreatedAt = createdAt;
    }

    public Guid AttachmentId { get; private set; }

    public Guid CareTaskId { get; private set; }

    public Guid WorkerId { get; private set; }

    public Guid WorkerSessionId { get; private set; }

    public int InvitationGeneration { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static WorkerPhotoBinding Create(
        Guid attachmentId,
        Guid careTaskId,
        Guid workerId,
        Guid workerSessionId,
        int invitationGeneration,
        DateTimeOffset createdAt)
    {
        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException("Attachment identifier cannot be empty Guid.", nameof(attachmentId));
        }

        if (careTaskId == Guid.Empty)
        {
            throw new ArgumentException("CareTask identifier cannot be empty Guid.", nameof(careTaskId));
        }

        if (workerId == Guid.Empty)
        {
            throw new ArgumentException("Worker identifier cannot be empty Guid.", nameof(workerId));
        }

        if (workerSessionId == Guid.Empty)
        {
            throw new ArgumentException("WorkerSession identifier cannot be empty Guid.", nameof(workerSessionId));
        }

        if (invitationGeneration <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(invitationGeneration), "InvitationGeneration must be positive.");
        }

        return new WorkerPhotoBinding(
            attachmentId,
            careTaskId,
            workerId,
            workerSessionId,
            invitationGeneration,
            createdAt);
    }
}
