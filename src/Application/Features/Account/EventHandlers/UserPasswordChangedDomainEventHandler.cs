using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Events;
using MediatR;

namespace HQSCare.Application.Features.Account.EventHandlers;

internal sealed class UserPasswordChangedDomainEventHandler(
    IPasswordChangeGateService passwordChangeGateService)
    : INotificationHandler<DomainEventNotification<UserPasswordChangedDomainEvent>>
{
    public async Task Handle(DomainEventNotification<UserPasswordChangedDomainEvent> notification, CancellationToken cancellationToken)
    {
        await passwordChangeGateService.ClearMustChangePasswordAsync(notification.DomainEvent.UserId, cancellationToken);
    }
}
