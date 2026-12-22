using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Notifications.Commands.DeleteNotification;

internal sealed class DeleteNotificationCommandHandler(
    INotificationRepository notifications,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<DeleteNotificationCommand, Result>
{
    public async Task<Result> Handle(DeleteNotificationCommand request, CancellationToken cancellationToken)
    {
        var notification = await notifications.GetByIdAsync(request.NotificationId, cancellationToken);
        if (notification is null || notification.UserId != currentUser.Id)
        {
            return Result.Failure(NotificationErrors.NotFound(request.NotificationId));
        }

        notification.SoftDelete(timeProvider.GetUtcNow());
        return Result.Success();
    }
}
