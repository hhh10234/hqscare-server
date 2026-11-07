namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record SeasonalStageDto
{
    public Guid Id { get; init; }
    public int StageOrder { get; init; }
    public string StageName { get; init; } = string.Empty;
    public IReadOnlyList<CareActionDto> CareActions { get; init; } = [];
}
