namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record LifecycleStageDto
{
    public Guid Id { get; init; }
    public int StageOrder { get; init; }
    public string StageName { get; init; } = string.Empty;
    public string? TechnicalGuidance { get; init; }
    public string? Description { get; init; }
    public string? VietGapClauseRef { get; init; }
    public IReadOnlyList<SeasonalStageDto> SeasonalStages { get; init; } = [];
}
