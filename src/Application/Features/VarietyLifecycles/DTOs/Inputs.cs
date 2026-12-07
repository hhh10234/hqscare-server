using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.DTOs;

public sealed record CreateCareActionInput
{
    public string? CareType { get; init; }
    public string? Recurrence { get; init; }
    public int? CycleIntervalDays { get; init; }
    public string? Milestone { get; init; }
    public string? Instructions { get; init; }
    public Guid? DefaultInputProductId { get; init; }
    public decimal? DefaultQuantity { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; } = CareEnforcementLevel.Mandatory;
    public string? VietGapCriterionCode { get; init; }
    public int AllowedToleranceDays { get; init; } = 3;
    public string? RecommendedDosage { get; init; }
    public int? PreHarvestCutoffDays { get; init; }
}

public sealed record CreateSeasonalStageInput
{
    public int? StageOrder { get; init; }
    public string? StageName { get; init; }
    public int? ExpectedDurationDays { get; init; }
    public string? Description { get; init; }
    public string? TransitionCriteria { get; init; }
    public string? VietGapClauseRef { get; init; }
    public List<CreateCareActionInput>? CareActions { get; init; }
}

public sealed record CreateLifecycleStageInput
{
    public int? StageOrder { get; init; }
    public string? StageName { get; init; }
    public string? TechnicalGuidance { get; init; }
    public string? Description { get; init; }
    public string? VietGapClauseRef { get; init; }
    public List<CreateSeasonalStageInput>? SeasonalStages { get; init; }
}
