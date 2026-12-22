using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class Notification : BaseEntity, ISoftDeletable
{
    private Notification()
    {
    }

    private Notification(
        Guid id,
        Guid userId,
        string eventType,
        string content,
        DateTimeOffset createdAt,
        string? referenceRecordType,
        Guid? referenceRecordId,
        string? deduplicationKey)
        : base(id)
    {
        UserId = userId;
        EventType = eventType.Trim();
        Content = content.Trim();
        CreatedAt = createdAt;
        ReferenceRecordType = string.IsNullOrWhiteSpace(referenceRecordType) ? null : referenceRecordType.Trim();
        ReferenceRecordId = referenceRecordId;
        DeduplicationKey = string.IsNullOrWhiteSpace(deduplicationKey) ? null : deduplicationKey.Trim();
        IsRead = false;
    }

    public const int MaxEventTypeLength = 50;
    public const int MaxContentLength = 1000;
    public const int MaxReferenceRecordTypeLength = 50;
    public const int MaxDeduplicationKeyLength = 160;

    public Guid UserId { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string Content { get; private set; } = string.Empty;

    public bool IsRead { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    public string? ReferenceRecordType { get; private set; }

    public Guid? ReferenceRecordId { get; private set; }

    public string? DeduplicationKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public User? User { get; private set; }

    public static Notification Create(
        Guid userId,
        string eventType,
        string content,
        DateTimeOffset createdAt,
        string? referenceRecordType = null,
        Guid? referenceRecordId = null,
        string? deduplicationKey = null)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User identifier cannot be empty Guid.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        if (eventType.Trim().Length > MaxEventTypeLength)
        {
            throw new ArgumentException($"Event type cannot exceed {MaxEventTypeLength} characters.", nameof(eventType));
        }

        if (content.Trim().Length > MaxContentLength)
        {
            throw new ArgumentException($"Content cannot exceed {MaxContentLength} characters.", nameof(content));
        }

        if (referenceRecordType != null && referenceRecordType.Trim().Length > MaxReferenceRecordTypeLength)
        {
            throw new ArgumentException($"Reference record type cannot exceed {MaxReferenceRecordTypeLength} characters.", nameof(referenceRecordType));
        }

        var normalizedDeduplicationKey = string.IsNullOrWhiteSpace(deduplicationKey) ? null : deduplicationKey.Trim();
        if (normalizedDeduplicationKey != null && normalizedDeduplicationKey.Length > MaxDeduplicationKeyLength)
        {
            throw new ArgumentException($"Deduplication key cannot exceed {MaxDeduplicationKeyLength} characters.", nameof(deduplicationKey));
        }

        return new Notification(
            Guid.NewGuid(),
            userId,
            eventType,
            content,
            createdAt,
            referenceRecordType,
            referenceRecordId,
            normalizedDeduplicationKey);
    }

    public void MarkAsRead()
    {
        IsRead = true;
    }

    public void SoftDelete(DateTimeOffset deletedAt)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = UserId;
    }
}
