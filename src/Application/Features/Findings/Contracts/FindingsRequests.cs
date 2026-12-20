namespace HQSCare.Application.Features.Findings.Contracts;

public sealed record CreateFindingRequest
{
    public DateOnly? RecordedDate { get; init; }
    public string? AffectedScope { get; init; }
    public Guid? AffectedZoneId { get; init; }
    public Guid? AffectedRowId { get; init; }
    public Guid? AffectedPlantId { get; init; }
    public Guid? InspectionResultId { get; init; }
    public string? Description { get; init; }
    public string? Notes { get; init; }
}

public sealed record AddFindingObservationRequest
{
    public DateOnly? ObservationDate { get; init; }
    public string? Observation { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record ResolveFindingRequest
{
    public DateOnly? ResolvedDate { get; init; }
    public string? ConcludingObservation { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record CorrectivePlannedResourceInput(
    Guid? InventoryItemId,
    decimal? PlannedQuantity);

public sealed record CreateCorrectiveCareTaskRequest
{
    public DateOnly? ExecutionDate { get; init; }
    public string? ChosenTreatment { get; init; }
    public string? WorkInstructions { get; init; }
    public string? Notes { get; init; }
    public string? FindingRowVersion { get; init; }
    public IReadOnlyList<CorrectivePlannedResourceInput?>? PlannedResources { get; init; }
}
