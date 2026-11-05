using HQSCare.Application.Features.Dashboards.Common.DTOs;

namespace HQSCare.Application.Features.Notifications.DTOs;

public sealed record OpenNotificationResultDto(
    Guid Id,
    bool IsRead,
    string TargetAvailability,
    SafeRecordDetailDto? Target);
