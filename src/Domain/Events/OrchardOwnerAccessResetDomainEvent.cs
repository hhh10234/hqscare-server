using HQSCare.Domain.Common;

namespace HQSCare.Domain.Events;

// ResetTokenHash is set when a reset link was issued and must be activated after commit; null when the owner completed the reset.
public sealed record OrchardOwnerAccessResetDomainEvent(Guid UserId, string Username, string? ResetTokenHash, DateTimeOffset OccurredOn)
    : DomainEvent(OccurredOn);
