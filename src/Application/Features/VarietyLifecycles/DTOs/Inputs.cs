namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record CreateCareActionInput
{
    public string? CareType { get; init; }
    public string? Recurrence { get; init; }
    public int? CycleIntervalDays { get; init; }
    public string? Milestone { get; init; }
    public string? Instructions { get; init; }
    public Guid? DefaultInventoryItemId { get; init; }
    public decimal? DefaultQuantity { get; init; }
}

public sealed record CreateSeasonalStageInput
{
    public int? StageOrder { get; init; }
    public string? StageName { get; init; }
    public List<CreateCareActionInput>? CareActions { get; init; }
}

public sealed record CreateLifecycleStageInput
{
    public int? StageOrder { get; init; }
    public string? StageName { get; init; }
    public string? TechnicalGuidance { get; init; }
    public List<CreateSeasonalStageInput>? SeasonalStages { get; init; }
}
