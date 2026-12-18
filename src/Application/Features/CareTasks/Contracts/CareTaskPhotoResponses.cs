namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed record AttachmentResponse(
    Guid Id,
    Guid TaskId,
    string FileName,
    long FileSize,
    string ContentType,
    int Width,
    int Height,
    DateTimeOffset UploadedAt);

public sealed record CareTaskPhotoAttachmentResponse
{
    public required Guid PhotoId { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required long FileSize { get; init; }
    public required DateTimeOffset UploadedAt { get; init; }
    public required string DownloadUrl { get; init; }
}

public sealed record CareTaskPhotoStreamResponse(
    Stream ContentStream,
    string ContentType,
    string FileName,
    long FileSize);
