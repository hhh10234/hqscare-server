namespace HQSCare.Application.Features.Inspections.Contracts;

public record CreateInspectionRequest
{
    public DateOnly? InspectionDate { get; init; }
    public string? Scope { get; init; }
    public Guid? TargetZoneId { get; init; }
    public Guid? TargetRowId { get; init; }
    public Guid? TargetPlantId { get; init; }
    public Guid? PlannedCareActionId { get; init; }
    public string? Result { get; init; }
    public string? Notes { get; init; }
}

public sealed record CorrectOrchardInspectionRequest : CreateInspectionRequest
{
    public string Reason { get; init; } = string.Empty;
    public string RowVersion { get; init; } = string.Empty;
}
