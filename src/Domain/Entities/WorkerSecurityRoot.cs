namespace HQSCare.Domain.Entities;

public sealed class WorkerSecurityRoot
{
    public const int MaxIdentifierLength = 64;

    private WorkerSecurityRoot()
    {
    }

    private WorkerSecurityRoot(byte id, string deploymentId, string restoreEpoch, DateTimeOffset updatedAt)
    {
        Id = id;
        DeploymentId = deploymentId;
        RestoreEpoch = restoreEpoch;
        UpdatedAt = updatedAt;
    }

    public byte Id { get; private set; }

    public string DeploymentId { get; private set; } = string.Empty;

    public string RestoreEpoch { get; private set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WorkerSecurityRoot Create(string deploymentId, string restoreEpoch, DateTimeOffset updatedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deploymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(restoreEpoch);
        return new WorkerSecurityRoot(1, deploymentId.Trim(), restoreEpoch.Trim(), updatedAt);
    }

    public void RotateEpoch(string newRestoreEpoch, DateTimeOffset updatedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newRestoreEpoch);
        RestoreEpoch = newRestoreEpoch.Trim();
        UpdatedAt = updatedAt;
    }
}
