using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class ChangeHistory : BaseEntity
{
    private ChangeHistory()
    {
    }

    private ChangeHistory(
        Guid id,
        string entityType,
        Guid entityId,
        string action,
        string? changedFields,
        string? oldValues,
        string? newValues,
        string? reason,
        Guid? changedBy,
        ActorType actorType,
        DateTimeOffset changedAt,
        string? clientIp)
        : base(id)
    {
        EntityType = entityType.Trim();
        EntityId = entityId;
        Action = action.Trim();
        ChangedFields = changedFields;
        OldValues = oldValues;
        NewValues = newValues;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        ChangedBy = changedBy;
        ActorType = actorType;
        ChangedAt = changedAt;
        ClientIp = clientIp;
    }

    public const int MaxEntityTypeLength = 50;
    public const int MaxActionLength = 20;
    public const int MaxReasonLength = 500;
    public const int MaxClientIpLength = 45;

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string? ChangedFields { get; private set; }

    public string? OldValues { get; private set; }

    public string? NewValues { get; private set; }

    public string? Reason { get; private set; }

    public Guid? ChangedBy { get; private set; }

    public ActorType ActorType { get; private set; } = ActorType.User;

    public DateTimeOffset ChangedAt { get; private set; }

    public string? ClientIp { get; private set; }

    public User? Changer { get; private set; }

    public Guid? SecurityOperationId { get; private set; }

    public SecurityOperationHistoryStep? SecurityOperationStep { get; private set; }

    public static ChangeHistory Create(
        string entityType,
        Guid entityId,
        string action,
        string? changedFields,
        string? oldValues,
        string? newValues,
        string? reason,
        Guid? changedBy,
        ActorType actorType,
        DateTimeOffset changedAt,
        string? clientIp = null,
        Guid? securityOperationId = null,
        SecurityOperationHistoryStep? securityOperationStep = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);

        if (entityId == Guid.Empty)
        {
            throw new ArgumentException("Entity identifier cannot be empty Guid.", nameof(entityId));
        }

        if (entityType.Trim().Length > MaxEntityTypeLength)
        {
            throw new ArgumentException($"Entity type cannot exceed {MaxEntityTypeLength} characters.", nameof(entityType));
        }

        if (action.Trim().Length > MaxActionLength)
        {
            throw new ArgumentException($"Action cannot exceed {MaxActionLength} characters.", nameof(action));
        }

        if (reason != null && reason.Trim().Length > MaxReasonLength)
        {
            throw new ArgumentException($"Reason cannot exceed {MaxReasonLength} characters.", nameof(reason));
        }

        if (changedBy == Guid.Empty)
        {
            throw new ArgumentException("ChangedBy identifier cannot be empty Guid when provided.", nameof(changedBy));
        }

        if (securityOperationId.HasValue != securityOperationStep.HasValue
            || securityOperationId == Guid.Empty
            || (securityOperationStep.HasValue && !Enum.IsDefined(securityOperationStep.Value)))
        {
            throw new ArgumentException("Security operation correlation requires a nonempty identifier and a valid history step.");
        }

        var history = new ChangeHistory(
            Guid.NewGuid(),
            entityType,
            entityId,
            action,
            changedFields,
            oldValues,
            newValues,
            reason,
            changedBy,
            actorType,
            changedAt,
            clientIp)
        {
            SecurityOperationId = securityOperationId,
            SecurityOperationStep = securityOperationStep
        };
        return history;
    }
}
