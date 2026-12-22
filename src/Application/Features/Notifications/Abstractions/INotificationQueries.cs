using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications.Contracts;

namespace HQSCare.Application.Features.Notifications;

public interface INotificationQueries
{
    Task<PaginatedList<NotificationResponse>> GetPagedByUserIdAsync(
        Guid userId,
        bool? isRead,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
