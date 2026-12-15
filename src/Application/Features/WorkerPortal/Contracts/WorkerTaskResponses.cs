using System.Text.Json.Serialization;

namespace HQSCare.Application.Features.WorkerPortal.Contracts;

public sealed record WorkerTaskTargetResponse(
    string Scope,
    Guid? TargetZoneId,
    string? ZoneName,
    Guid? TargetRowId,
    string? RowName,
    Guid? TargetPlantId,
    string? PlantCode);

public sealed record WorkerTaskDetailResponse(
    Guid Id,
    string TaskType,
    string Status,
    DateOnly ExecutionDate,
    DateTimeOffset? StartedAt,
    string? WorkInstructions,
    string? Notes,
    string? ReworkReason,
    string RowVersion,
    WorkerTaskTargetResponse Target);

public sealed record WorkerProgressUpdateItemResponse(
    Guid Id,
    string Note,
    string IssueFlag,
    DateTimeOffset UpdatedAt);

public sealed class WorkerProgressUpdateResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private string _rowVersion = string.Empty;

    [JsonConstructor]
    public WorkerProgressUpdateResponse(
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

    public WorkerProgressUpdateResponse(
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

public sealed record WorkerResourceItemResponse(
    Guid InventoryItemId,
    string Name,
    string Unit,
    decimal PlannedQuantity);

public sealed record WorkerTargetPlantItemResponse(
    Guid PlantId,
    string PlantCode,
    string? RowName,
    string? ZoneName);
