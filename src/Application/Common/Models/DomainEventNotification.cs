using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Common.Models;

public sealed class DomainEventNotification<TDomainEvent>(TDomainEvent domainEvent) : INotification
    where TDomainEvent : IDomainEvent
{
    public TDomainEvent DomainEvent { get; } = domainEvent;
}
