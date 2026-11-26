namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record AttachmentDto(
    Guid Id,
    Guid TaskId,
    string FileName,
    long FileSize,
    string ContentType,
    int Width,
    int Height,
    DateTimeOffset UploadedAt);
