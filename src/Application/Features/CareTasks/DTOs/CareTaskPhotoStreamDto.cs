namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CareTaskPhotoStreamDto(
    Stream ContentStream,
    string ContentType,
    string FileName,
    long FileSize);
