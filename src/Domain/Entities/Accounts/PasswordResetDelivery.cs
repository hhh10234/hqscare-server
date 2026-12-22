using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public enum PasswordResetDeliveryStatus
{
    Pending = 0,
    Claimed = 1,
    Activated = 2,
    Failed = 3,
    Discarded = 4
}

public sealed class PasswordResetDelivery : BaseEntity
{
    private PasswordResetDelivery()
    {
    }

    private PasswordResetDelivery(
        Guid id,
        Guid userId,
        int generation,
        DateTimeOffset createdAt,
        PasswordResetDeliveryStatus status = PasswordResetDeliveryStatus.Pending)
        : base(id)
    {
        UserId = userId;
        Generation = generation;
        CreatedAt = createdAt;
        Status = status;
        AttemptNumber = 0;
    }

    public Guid UserId { get; private set; }

    public int Generation { get; private set; }

    public PasswordResetDeliveryStatus Status { get; private set; }

    public int AttemptNumber { get; private set; }

    public string? LeaseOwner { get; private set; }

    public DateTimeOffset? LeaseExpiresAtUtc { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static PasswordResetDelivery Create(
        Guid userId,
        int generation,
        DateTimeOffset createdAt)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId cannot be empty.", nameof(userId));
        }

        if (generation < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(generation), "Generation must be at least 1.");
        }

        return new PasswordResetDelivery(
            Guid.NewGuid(),
            userId,
            generation,
            createdAt);
    }

    public static PasswordResetDelivery CreateSynthetic(DateTimeOffset createdAt)
    {
        return new PasswordResetDelivery(
            Guid.NewGuid(),
            Guid.NewGuid(),
            1,
            createdAt,
            PasswordResetDeliveryStatus.Discarded);
    }

    public void Claim(string leaseOwner, DateTimeOffset leaseExpiresAtUtc)
    {
        if (string.IsNullOrWhiteSpace(leaseOwner))
        {
            throw new ArgumentException("LeaseOwner cannot be empty.", nameof(leaseOwner));
        }

        Status = PasswordResetDeliveryStatus.Claimed;
        AttemptNumber++;
        LeaseOwner = leaseOwner;
        LeaseExpiresAtUtc = leaseExpiresAtUtc;
    }

    public void MarkActivated()
    {
        Status = PasswordResetDeliveryStatus.Activated;
        LeaseExpiresAtUtc = null;
    }

    public void MarkFailed()
    {
        Status = PasswordResetDeliveryStatus.Failed;
        LeaseExpiresAtUtc = null;
    }
}
