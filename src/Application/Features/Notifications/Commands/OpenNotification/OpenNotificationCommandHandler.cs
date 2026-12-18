using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Notifications.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Notifications.Commands.OpenNotification;

internal sealed class OpenNotificationCommandHandler(
    INotificationRepository notificationRepository,
    IRecordDetailQueries recordDetailQueries,
    ICurrentUser currentUser)
    : IRequestHandler<OpenNotificationCommand, Result<OpenNotificationResultResponse>>
{
    public const string TargetAvailable = "Available";
    public const string TargetUnavailable = "Unavailable";
    public const string TargetUnsupportedType = "UnsupportedType";

    public async Task<Result<OpenNotificationResultResponse>> Handle(
        OpenNotificationCommand request, CancellationToken cancellationToken)
    {
        var notification = await notificationRepository.GetByIdAsync(request.NotificationId, cancellationToken);
        if (notification is null || notification.UserId != currentUser.Id)
        {
            return Result.Failure<OpenNotificationResultResponse>(NotificationErrors.NotFound(request.NotificationId));
        }

        if (!notification.IsRead)
        {
            notification.MarkAsRead();
        }

        if (string.IsNullOrWhiteSpace(notification.ReferenceRecordType) || notification.ReferenceRecordId is null)
        {
            return Result.Success(new OpenNotificationResultResponse(
                notification.Id,
                notification.IsRead,
                TargetUnavailable,
                null));
        }

        if (!RecordTypeWhitelist.IsAllowed(notification.ReferenceRecordType))
        {
            return Result.Success(new OpenNotificationResultResponse(
                notification.Id,
                notification.IsRead,
                TargetUnsupportedType,
                null));
        }

        var normalizedType = RecordTypeWhitelist.Normalize(notification.ReferenceRecordType)!;
        var isHtx = currentUser.IsInRole(Roles.CooperativeRepresentative);

        var targetDetail = await recordDetailQueries.GetRecordDetailAsync(
            normalizedType,
            notification.ReferenceRecordId.Value,
            currentUser.Id,
            isHtx,
            cancellationToken);

        var availability = targetDetail is not null ? TargetAvailable : TargetUnavailable;

        return Result.Success(new OpenNotificationResultResponse(
            notification.Id,
            notification.IsRead,
            availability,
            targetDetail));
    }
}
