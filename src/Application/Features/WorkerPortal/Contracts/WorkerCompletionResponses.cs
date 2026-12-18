namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed record WorkerCompletionTextDescriptorResponse(
    bool IsNull,
    long ChunkCount);

public sealed record WorkerCurrentCompletionResponse(
    DateTimeOffset CompletedAt,
    Guid? CompletedByWorkerId,
    long PhotoCount,
    WorkerCompletionTextDescriptorResponse CompletionNotes,
    WorkerCompletionTextDescriptorResponse ReworkReason);

public sealed record WorkerCompletionHistoryItemResponse(
    long HistoryOrdinal,
    DateTimeOffset CompletedAt,
    Guid? CompletedByWorkerId,
    DateTimeOffset? ReworkRequestedAt,
    long PhotoCount,
    WorkerCompletionTextDescriptorResponse CompletionNotes,
    WorkerCompletionTextDescriptorResponse ReworkReason);

public sealed record WorkerCompletionPhotoItemResponse(
    long PhotoOrdinal,
    Guid Id,
    string FileName,
    string ContentType,
    long FileSize,
    DateTimeOffset UploadedAt,
    string DownloadUrl);

public sealed record WorkerCompletionTextChunkResponse(
    long ChunkOrdinal,
    string Text);

public sealed record WorkerAttachmentResponse(
    Guid Id,
    Guid TaskId,
    string FileName,
    long FileSize,
    string ContentType,
    int Width,
    int Height,
    DateTimeOffset UploadedAt,
    string DownloadUrl);

public sealed record WorkerCompleteTaskResponse(
    Guid Id,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string RowVersion);

public sealed record WorkerPhotoStreamResponse(
    Stream ContentStream,
    string ContentType,
    string FileName,
    long FileSize);
