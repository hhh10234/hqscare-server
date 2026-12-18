using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants.Contracts;

public sealed record PlantDetailResponse(
    Guid Id,
    byte[] RowVersion,
    PlantLocationResponse Location,
    Guid VarietyId,
    string VarietyName,
    DateOnly PlantingDate,
    PlantLifecycleStatus LifecycleStatus,
    bool IsEnded,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    string? Notes,
    Guid? ReplacesPlantId,
    IReadOnlyList<PlantStatusHistoryItemResponse> StatusHistory,
    IReadOnlyList<PlantPositionHistoryItemResponse> PositionHistory,
    int PositionHistoryCount,
    PlantLinkedHistoryResponse LinkedHistory);

public sealed record PlantFindingHistoryItemResponse(
    Guid Id,
    DateOnly RecordedDate,
    FindingStatus Status,
    string Description,
    DateOnly? ResolvedDate,
    Guid? InspectionResultId);

public sealed record PlantInformationResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid PlantPositionId { get; init; }
    public Guid VarietyId { get; init; }
    public DateOnly PlantingDate { get; init; }
    public string? Notes { get; init; }
    public PlantLifecycleStatus LifecycleStatus { get; init; }
    public DateOnly StatusEffectiveDate { get; init; }
    public string? StatusReason { get; init; }
    public Guid? ReplacesPlantId { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public PlantInformationResponse()
    {
    }

    public PlantInformationResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record PlantInspectionHistoryItemResponse(
    Guid Id,
    DateOnly InspectionDate,
    InspectionOutcome Result,
    string? Notes);

// Counts are totals in the database; each list holds only the newest items (SPEC section 14).
public sealed record PlantLinkedHistoryResponse(
    IReadOnlyList<PlantTaskHistoryItemResponse> CareTasks,
    int CareTaskCount,
    IReadOnlyList<PlantTaskHistoryItemResponse> CorrectiveTasks,
    int CorrectiveTaskCount,
    IReadOnlyList<PlantInspectionHistoryItemResponse> Inspections,
    int InspectionCount,
    IReadOnlyList<PlantFindingHistoryItemResponse> Findings,
    int FindingCount,
    bool HarvestHistoryAvailable);

public sealed record PlantLocationResponse(
    Guid PositionId,
    int PositionCode,
    Guid RowId,
    string RowName,
    Guid ZoneId,
    string ZoneName,
    GeoJsonPoint Location);

public sealed record PlantOpenTaskResponse(
    Guid Id,
    CareTaskType TaskType,
    CareTaskTargetScope TargetScope,
    CareTaskStatus Status,
    DateOnly ExecutionDate);

public sealed record PlantOpenTasksSnapshotResponse(
    int OpenTaskCount,
    string? Version,
    IReadOnlyList<PlantOpenTaskResponse> Tasks);

public sealed record PlantPositionHistoryResponse(
    PlantLocationResponse Location,
    IReadOnlyList<PlantPositionHistoryItemResponse> Plants,
    int PlantCount,
    bool IsPositionDeleted = false);

public sealed record PlantPositionHistoryItemResponse(
    Guid PlantId,
    Guid VarietyId,
    string VarietyName,
    DateOnly PlantingDate,
    PlantLifecycleStatus LifecycleStatus,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    Guid? ReplacesPlantId);

public sealed record PlantPositionSummaryResponse(
    Guid Id,
    Guid PlantingRowId,
    string PositionCode
);

public sealed record PlantStatusHistoryItemResponse(
    PlantLifecycleStatus Status,
    DateOnly EffectiveDate,
    string? Reason);

public sealed record PlantTaskHistoryItemResponse(
    Guid Id,
    CareTaskType TaskType,
    CareTaskTargetScope TargetScope,
    CareTaskStatus Status,
    DateOnly ExecutionDate,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VerifiedAt,
    string? CareType,
    Guid? FindingId);

public sealed record PositionPlantClassificationResponse(
    Guid PositionId,
    string PositionCode,
    bool IsOccupied,
    Guid? ActivePlantId,
    byte[]? ActivePlantRowVersion,
    bool HasAnyHistory
);

public sealed record RegisterPlantsResponse(
    int RegisteredCount,
    IReadOnlyList<Guid> RegisteredPlantIds,
    IReadOnlyList<Guid> RegisteredPositionIds,
    int SkippedOccupiedCount,
    IReadOnlyList<Guid> SkippedOccupiedPositionIds
);

public sealed record ReplacePlantResponse(Guid Id);

public sealed record RowCandidatePositionsProjectionResponse(
    Guid PositionId,
    string PositionCode,
    bool HasAnyHistory
);
