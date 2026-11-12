using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Events;
using MediatR;

namespace HQSCare.Application.Features.Users.EventHandlers;

internal sealed class OrchardOwnerAccessResetDomainEventHandler(ILoginAttemptService loginAttemptService)
    : INotificationHandler<DomainEventNotification<OrchardOwnerAccessResetDomainEvent>>
{
    public async Task Handle(DomainEventNotification<OrchardOwnerAccessResetDomainEvent> notification, CancellationToken cancellationToken)
    {
        var username = notification.DomainEvent.Username;
        if (!await loginAttemptService.TryUnlockAsync(username, cancellationToken))
        {
            await loginAttemptService.ResetAsync(username, cancellationToken);
        }
    }
}
