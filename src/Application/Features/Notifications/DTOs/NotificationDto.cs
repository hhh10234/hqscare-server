namespace HQSCare.Application.Features.Notifications.DTOs;

public sealed record NotificationDto(
    Guid Id,
    string EventType,
    string Content,
    bool IsRead,
    DateTimeOffset CreatedAt,
    string? ReferenceRecordType,
    Guid? ReferenceRecordId);
