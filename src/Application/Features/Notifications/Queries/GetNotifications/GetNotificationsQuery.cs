using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Notifications.Queries.GetNotifications;

public sealed record GetNotificationsQuery(
    int PageNumber = 1,
    int PageSize = 20,
    bool? IsRead = null) : IQuery<Result<PaginatedList<NotificationResponse>>>, IPaginatedQuery;
