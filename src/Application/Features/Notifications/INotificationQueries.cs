using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications.DTOs;

namespace HQSCare.Application.Features.Notifications;

public interface INotificationQueries
{
    Task<PaginatedList<NotificationDto>> GetPagedByUserIdAsync(
        Guid userId,
        bool? isRead,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
