using HQSCare.Domain.Common;

namespace HQSCare.Domain.Events;

public sealed record OrchardOwnerAccessResetDomainEvent(string Username, DateTimeOffset OccurredOn) : DomainEvent(OccurredOn);
