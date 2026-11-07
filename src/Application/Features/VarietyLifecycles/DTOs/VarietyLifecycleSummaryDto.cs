namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record VarietyLifecycleSummaryDto
{
    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public int CurrentVersion { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public int StageCount { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}
