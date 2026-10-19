namespace HQSCare.Domain.Common;

public abstract record DomainEvent(DateTimeOffset OccurredOn) : IDomainEvent;
