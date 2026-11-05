using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Notifications.Queries.GetNotifications;

internal sealed class GetNotificationsQueryHandler(
    INotificationQueries notificationQueries,
    ICurrentUser currentUser)
    : IRequestHandler<GetNotificationsQuery, Result<PaginatedList<NotificationDto>>>
{
    public async Task<Result<PaginatedList<NotificationDto>>> Handle(
        GetNotificationsQuery request, CancellationToken cancellationToken)
    {
        var result = await notificationQueries.GetPagedByUserIdAsync(
            currentUser.Id,
            request.IsRead,
            request.PageNumber,
            request.PageSize,
            cancellationToken);

        return Result.Success(result);
    }
}
