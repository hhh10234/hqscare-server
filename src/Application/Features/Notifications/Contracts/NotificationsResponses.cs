using HQSCare.Application.Features.Dashboards.Contracts;

namespace HQSCare.Application.Features.Notifications.Contracts;

public sealed record NotificationResponse(
    Guid Id,
    string EventType,
    string Content,
    bool IsRead,
    DateTimeOffset CreatedAt,
    string? ReferenceRecordType,
    Guid? ReferenceRecordId);

public sealed record OpenNotificationResultResponse(
    Guid Id,
    bool IsRead,
    string TargetAvailability,
    SafeRecordDetailResponse? Target);
