using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class SecurityOperation : BaseEntity
{
    public const int FingerprintLength = 64;
    public const int MaxReasonLength = 500;

    private SecurityOperation()
    {
    }

    public Guid ActorId { get; private set; }

    public Guid TargetUserId { get; private set; }

    public SecurityOperationType Type { get; private set; }

    public string Fingerprint { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset RevocationCutoff { get; private set; }

    public DateTimeOffset? BusinessCommittedAt { get; private set; }

    public SecurityOperationState RevocationState { get; private set; }

    public SecurityOperationState UnlockState { get; private set; }

    public DateTimeOffset? RevocationDispatchedAt { get; private set; }

    public DateTimeOffset? UnlockDispatchedAt { get; private set; }

    public DateTimeOffset? RevocationCompletedAt { get; private set; }

    public DateTimeOffset? UnlockCompletedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static SecurityOperation Create(
        Guid operationId,
        Guid actorId,
        Guid targetUserId,
        SecurityOperationType type,
        string fingerprint,
        string reason,
        DateTimeOffset now)
    {
        if (operationId == Guid.Empty || actorId == Guid.Empty || targetUserId == Guid.Empty)
        {
            throw new ArgumentException("Operation, actor and target identifiers must not be empty.");
        }

        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (fingerprint.Length != FingerprintLength || !fingerprint.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Request fingerprint must be a SHA-256 hexadecimal value.", nameof(fingerprint));
        }

        if (reason.Trim().Length > MaxReasonLength)
        {
            throw new ArgumentException("Operation reason exceeds the maximum length.", nameof(reason));
        }

        return new SecurityOperation
        {
            Id = operationId,
            ActorId = actorId,
            TargetUserId = targetUserId,
            Type = type,
            Fingerprint = fingerprint.ToLowerInvariant(),
            Reason = reason.Trim(),
            CreatedAt = now.ToUniversalTime(),
            RevocationCutoff = now.ToUniversalTime(),
            RevocationState = type == SecurityOperationType.Unlock
                ? SecurityOperationState.NotRequired : SecurityOperationState.IntentRecorded,
            UnlockState = type == SecurityOperationType.Unlock
                ? SecurityOperationState.IntentRecorded : SecurityOperationState.NotRequired
        };
    }

    public bool Matches(Guid actorId, Guid targetUserId, SecurityOperationType type, string fingerprint)
        => ActorId == actorId && TargetUserId == targetUserId && Type == type
            && string.Equals(Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase);

    public SecurityOperationState GetState(SecurityOperationStep step)
        => step switch
        {
            SecurityOperationStep.Revocation => RevocationState,
            SecurityOperationStep.Unlock => UnlockState,
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };

    public SecurityOperationEvent StartDispatch(SecurityOperationStep step, DateTimeOffset now)
    {
        if (GetState(step) != SecurityOperationState.IntentRecorded)
        {
            throw new InvalidOperationException("Only a recorded intent can be claimed for dispatch.");
        }

        var intentAt = step == SecurityOperationStep.Unlock && Type == SecurityOperationType.ResetAccess
            ? BusinessCommittedAt : CreatedAt;
        if (intentAt is null || now < intentAt.Value)
        {
            throw new ArgumentOutOfRangeException(nameof(now), "Dispatch cannot precede the step intent.");
        }

        if (step == SecurityOperationStep.Revocation)
        {
            RevocationState = SecurityOperationState.DispatchStarted;
            RevocationDispatchedAt = now.ToUniversalTime();
        }
        else
        {
            UnlockState = SecurityOperationState.DispatchStarted;
            UnlockDispatchedAt = now.ToUniversalTime();
        }

        return SecurityOperationEvent.Create(Id, step, SecurityOperationState.DispatchStarted, now);
    }

    public SecurityOperationEvent CompleteStep(
        SecurityOperationStep step, SecurityOperationState outcome, DateTimeOffset now)
    {
        var state = GetState(step);
        var dispatchedAt = step == SecurityOperationStep.Revocation ? RevocationDispatchedAt : UnlockDispatchedAt;
        var completedAt = step == SecurityOperationStep.Revocation ? RevocationCompletedAt : UnlockCompletedAt;
        if ((state != SecurityOperationState.DispatchStarted && state != SecurityOperationState.Unknown)
            || (outcome != SecurityOperationState.Applied && outcome != SecurityOperationState.NoChange
                && outcome != SecurityOperationState.Rejected && outcome != SecurityOperationState.Unknown)
            || (state == SecurityOperationState.Unknown && outcome == SecurityOperationState.Unknown))
        {
            throw new InvalidOperationException("A dispatched step requires a new evidenced outcome.");
        }

        if (dispatchedAt is null || now < dispatchedAt.Value || (completedAt.HasValue && now < completedAt.Value))
        {
            throw new ArgumentOutOfRangeException(nameof(now), "Outcome cannot precede dispatch.");
        }

        if (step == SecurityOperationStep.Revocation)
        {
            RevocationState = outcome;
            RevocationCompletedAt = now.ToUniversalTime();
        }
        else
        {
            UnlockState = outcome;
            UnlockCompletedAt = now.ToUniversalTime();
        }

        return SecurityOperationEvent.Create(Id, step, outcome, now);
    }

    public SecurityOperationEvent? RecordBusinessCommit(DateTimeOffset now)
    {
        if (Type == SecurityOperationType.Unlock || BusinessCommittedAt is not null
            || (RevocationState != SecurityOperationState.Applied && RevocationState != SecurityOperationState.NoChange))
        {
            throw new InvalidOperationException("Business commit requires confirmed revocation and must occur once.");
        }

        if (RevocationCompletedAt is null || now < RevocationCompletedAt.Value)
        {
            throw new ArgumentOutOfRangeException(nameof(now), "Business commit cannot precede confirmed revocation.");
        }

        BusinessCommittedAt = now.ToUniversalTime();
        if (Type != SecurityOperationType.ResetAccess)
        {
            return null;
        }

        UnlockState = SecurityOperationState.IntentRecorded;
        return SecurityOperationEvent.Create(Id, SecurityOperationStep.Unlock, SecurityOperationState.IntentRecorded, now);
    }
}
