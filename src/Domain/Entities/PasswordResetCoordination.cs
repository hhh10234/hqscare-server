using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class PasswordResetCoordination : BaseEntity
{
    private PasswordResetCoordination()
    {
    }

    private PasswordResetCoordination(Guid userId, int latestCommittedGeneration)
        : base(userId)
    {
        UserId = userId;
        LatestCommittedGeneration = latestCommittedGeneration;
    }

    public Guid UserId { get; private set; }

    public int LatestCommittedGeneration { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static PasswordResetCoordination Create(Guid userId, int initialGeneration = 1)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }

        if (initialGeneration < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(initialGeneration), "Initial generation must be at least 1.");
        }

        return new PasswordResetCoordination(userId, initialGeneration);
    }

    public void IncrementGeneration()
    {
        LatestCommittedGeneration++;
    }
}
