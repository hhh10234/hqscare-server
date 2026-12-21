namespace HQSCare.Application.Features.Inspections.Contracts;

public sealed record CreateInspectionRequest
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
