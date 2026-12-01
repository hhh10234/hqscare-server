namespace HQSCare.Application.Features.CareTasks.DTOs;

public sealed record CareTaskPhotoAttachmentDto
{
    public required Guid PhotoId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required long FileSize { get; init; }
    public required DateTimeOffset UploadedAt { get; init; }
    public required string DownloadUrl { get; init; }
}
