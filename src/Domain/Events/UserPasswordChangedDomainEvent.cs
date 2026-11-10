using HQSCare.Domain.Common;

namespace HQSCare.Domain.Events;

public sealed record UserPasswordChangedDomainEvent(Guid UserId, DateTimeOffset OccurredOn) : DomainEvent(OccurredOn);
