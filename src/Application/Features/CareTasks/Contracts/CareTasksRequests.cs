using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks.Contracts;

public sealed record CancelCareTaskRequest
{
    public string CancellationReason { get; init; } = string.Empty;
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record CompleteCareTaskRequest(
    IReadOnlyList<Guid> PhotoAttachmentIds,
    string? CompletionNotes,
    string RowVersion);

public sealed record CreateRoutineCareTaskRequest
{
    public CareTaskTargetScope TargetScope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public IReadOnlyList<Guid>? SpecificPlantIds { get; init; }
    public DateOnly ExecutionDate { get; init; }
    public CareTaskExecutionMethod ExecutionMethod { get; init; }
    public Guid CropSeasonId { get; init; }
    public Guid CropSeasonStageId { get; init; }
    public Guid? ExpectedCareId { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<PlannedResourceInput>? PlannedResources { get; init; }
}

public sealed record PlannedResourceInput
{
    public Guid InventoryItemId { get; init; }
    public decimal PlannedQuantity { get; init; }
}

public sealed record RecordTaskLaborCostRequest(
    decimal? TotalLaborCost,
    string? LaborCostNote,
    string? CorrectionReason,
    byte[] RowVersion);

public sealed record RequestCareTaskReworkRequest(string ReworkReason, string RowVersion);

public sealed record RescheduleCareTaskRequest
{
    public DateOnly NewExecutionDate { get; init; }
    public string? Reason { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record ResourceVerificationItem(
    Guid InventoryItemId,
    decimal? ActualQuantityUsed = null,
    decimal? ReturnedQuantity = null,
    decimal? DamagedQuantity = null,
    decimal? LostQuantity = null);

public sealed record ScheduleCareTaskRequest
{
    public string? RowVersion { get; init; }
    public DateOnly ExecutionDate { get; init; }
    public CareTaskTargetScope TargetScope { get; init; }
    public CareTaskExecutionMethod ExecutionMethod { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public IReadOnlyList<Guid>? SpecificPlantIds { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<PlannedResourceInput>? PlannedResources { get; init; }
}

public sealed record StartCareTaskRequest(string RowVersion);

public sealed record UpdateCareTaskDetailsRequest
{
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public CareTaskExecutionMethod ExecutionMethod { get; init; }
    public IReadOnlyList<PlannedResourceInput>? PlannedResources { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record UpdateCareTaskNotesRequest
{
    public string? Notes { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record VerifyCareTaskRequest(
    IReadOnlyList<ResourceVerificationItem>? ResourceVerifications,
    DateOnly? ActualVerifiedDate,
    decimal? TotalLaborCost,
    string RowVersion);
