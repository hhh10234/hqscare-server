namespace HQSCare.Domain.Entities;

public sealed class WorkerTaskSecurityState
{
    private WorkerTaskSecurityState()
    {
    }

    private WorkerTaskSecurityState(
        Guid careTaskId,
        int invitationGeneration,
        string restoreEpoch,
        bool isClosed,
        DateTimeOffset updatedAt)
    {
        CareTaskId = careTaskId;
        InvitationGeneration = invitationGeneration;
        RestoreEpoch = restoreEpoch;
        IsClosed = isClosed;
        UpdatedAt = updatedAt;
    }

    public Guid CareTaskId { get; private set; }

    public int InvitationGeneration { get; private set; }

    public string RestoreEpoch { get; private set; } = string.Empty;

    public bool IsClosed { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static WorkerTaskSecurityState Create(
        Guid careTaskId,
        int generation,
        string restoreEpoch,
        DateTimeOffset updatedAt)
    {
        return new WorkerTaskSecurityState(careTaskId, generation, restoreEpoch, isClosed: false, updatedAt);
    }

    public int OpenNextGeneration(string restoreEpoch, DateTimeOffset updatedAt)
    {
        InvitationGeneration++;
        RestoreEpoch = restoreEpoch;
        IsClosed = false;
        UpdatedAt = updatedAt;
        return InvitationGeneration;
    }

    public void CloseGeneration(DateTimeOffset updatedAt)
    {
        IsClosed = true;
        UpdatedAt = updatedAt;
    }

    public void CloseForRestore(string newRestoreEpoch, DateTimeOffset updatedAt)
    {
        RestoreEpoch = newRestoreEpoch;
        IsClosed = true;
        UpdatedAt = updatedAt;
    }
}
