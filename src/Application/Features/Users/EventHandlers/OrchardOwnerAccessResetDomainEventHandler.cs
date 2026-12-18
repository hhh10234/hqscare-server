using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Events;
using MediatR;

namespace HQSCare.Application.Features.Users.EventHandlers;

internal sealed class OrchardOwnerAccessResetDomainEventHandler(
    ILoginAttemptService loginAttemptService,
    IAccessResetTokenService accessResetTokens)
    : INotificationHandler<DomainEventNotification<OrchardOwnerAccessResetDomainEvent>>
{
    public async Task Handle(DomainEventNotification<OrchardOwnerAccessResetDomainEvent> notification, CancellationToken cancellationToken)
    {
        var resetEvent = notification.DomainEvent;
        if (!await loginAttemptService.TryUnlockAsync(resetEvent.Username, cancellationToken))
        {
            await loginAttemptService.ResetAsync(resetEvent.Username, cancellationToken);
        }

        // Activate last: if unlocking fails the request fails and the delivered link stays unusable.
        if (resetEvent.ResetTokenHash is { } tokenHash)
        {
            await accessResetTokens.ActivateAsync(resetEvent.UserId, tokenHash, cancellationToken);
        }
    }
}
