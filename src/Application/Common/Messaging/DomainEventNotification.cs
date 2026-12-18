using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Messaging;

public sealed class DomainEventNotification<TDomainEvent>(TDomainEvent domainEvent) : INotification
    where TDomainEvent : IDomainEvent
{
    public TDomainEvent DomainEvent { get; } = domainEvent;
}
