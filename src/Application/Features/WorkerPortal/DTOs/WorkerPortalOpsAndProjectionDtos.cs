using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.WorkerPortal.DTOs;

public sealed record WorkerTaskTargetDto(
    string Scope,
    Guid? TargetZoneId,
    string? ZoneName,
    Guid? TargetRowId,
    string? RowCode,
    Guid? TargetPlantId,
    string? PlantCode);

public sealed record WorkerTaskDetailDto(
    Guid Id,
    string TaskType,
    string Status,
    DateOnly ExecutionDate,
    DateTimeOffset? StartedAt,
    string? WorkInstructions,
    string? Notes,
    string? ReworkReason,
    string RowVersion,
    WorkerTaskTargetDto Target);

public sealed record WorkerProgressUpdateItemDto(
    Guid Id,
    string Note,
    string IssueFlag,
    DateTimeOffset UpdatedAt);

public sealed record CreateWorkerProgressUpdateRequestDto(
    string? Note,
    string? IssueFlag,
    string? RowVersion);

public sealed class WorkerProgressUpdateResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public WorkerProgressUpdateResponseDto(
        Guid id,
        Guid taskId,
        string note,
        string issueFlag,
        DateTimeOffset updatedAt,
        string rowVersion)
    {
        Id = id;
        TaskId = taskId;
        Note = note;
        IssueFlag = issueFlag;
        UpdatedAt = updatedAt;
        _rowVersion = rowVersion;
    }

    public WorkerProgressUpdateResponseDto(
        Guid id,
        Guid taskId,
        string note,
        string issueFlag,
        DateTimeOffset updatedAt,
        Func<string> rowVersionProvider)
    {
        ArgumentNullException.ThrowIfNull(rowVersionProvider);

        Id = id;
        TaskId = taskId;
        Note = note;
        IssueFlag = issueFlag;
        UpdatedAt = updatedAt;
        _rowVersionProvider = rowVersionProvider;
    }

    public Guid Id { get; init; }

    public Guid TaskId { get; init; }

    public string Note { get; init; } = string.Empty;

    public string IssueFlag { get; init; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; init; }

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
}

public sealed record WorkerResourceItemDto(
    Guid InventoryItemId,
    string Name,
    string Unit,
    decimal PlannedQuantity);

public sealed record WorkerTargetPlantItemDto(
    Guid PlantId,
    string PlantCode,
    string? RowCode,
    string? ZoneName);

public sealed record WorkerCompletionTextDescriptorDto(
    bool IsNull,
    long ChunkCount);

public sealed record WorkerCurrentCompletionDto(
    DateTimeOffset CompletedAt,
    Guid? CompletedByWorkerId,
    long PhotoCount,
    WorkerCompletionTextDescriptorDto CompletionNotes,
    WorkerCompletionTextDescriptorDto ReworkReason);

public sealed record WorkerCompletionHistoryItemDto(
    long HistoryOrdinal,
    DateTimeOffset CompletedAt,
    Guid? CompletedByWorkerId,
    DateTimeOffset? ReworkRequestedAt,
    long PhotoCount,
    WorkerCompletionTextDescriptorDto CompletionNotes,
    WorkerCompletionTextDescriptorDto ReworkReason);

public sealed record WorkerCompletionPhotoItemDto(
    long PhotoOrdinal,
    Guid Id,
    string FileName,
    string ContentType,
    long FileSize,
    DateTimeOffset UploadedAt,
    string DownloadUrl);

public sealed record WorkerCompletionTextChunkDto(
    long ChunkOrdinal,
    string Text);

public sealed record WorkerAttachmentDto(
    Guid Id,
    Guid TaskId,
    string FileName,
    long FileSize,
    string ContentType,
    int Width,
    int Height,
    DateTimeOffset UploadedAt,
    string DownloadUrl);

public sealed record CompleteWorkerTaskRequestDto(
    IReadOnlyList<Guid>? PhotoAttachmentIds,
    string? CompletionNotes,
    string? RowVersion);

public sealed record WorkerCompleteTaskResponseDto(
    Guid Id,
    string Status,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    string RowVersion);

public sealed record WorkerPhotoStreamDto(
    Stream ContentStream,
    string ContentType,
    string FileName,
    long FileSize);
