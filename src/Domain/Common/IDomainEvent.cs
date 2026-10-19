namespace HQSCare.Domain.Common;

public interface IDomainEvent
{
    DateTimeOffset OccurredOn { get; }
}

