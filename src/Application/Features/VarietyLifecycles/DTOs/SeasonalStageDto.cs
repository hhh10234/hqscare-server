namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record SeasonalStageDto
{
    public Guid Id { get; init; }
    public int StageOrder { get; init; }
    public string StageName { get; init; } = string.Empty;
    public int? ExpectedDurationDays { get; init; }
    public string? Description { get; init; }
    public string? TransitionCriteria { get; init; }
    public string? VietGapClauseRef { get; init; }
    public IReadOnlyList<CareActionDto> CareActions { get; init; } = [];
}
