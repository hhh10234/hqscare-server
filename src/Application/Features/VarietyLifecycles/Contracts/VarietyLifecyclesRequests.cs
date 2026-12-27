using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Contracts;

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

public sealed record CreateVarietyLifecycleRequest(
    Guid? VarietyId,
    DateOnly? EffectiveDate,
    List<CreateLifecycleStageInput>? Stages,
    string? ProtocolCode = null,
    string? ProtocolName = null,
    string? StandardCode = null,
    string? StandardVersion = null,
    string? TechnicalReference = null,
    ProtocolScopeType ScopeType = ProtocolScopeType.AllVarietyOrchards,
    List<Guid>? DesignatedOrchardIds = null,
    bool PublishImmediately = true,
    string? ApproverTechnicalTitle = null,
    string? ApproverCredentialRef = null,
    string? ChangeSummary = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ReviewOn = null,
    List<Guid>? ExcludedOrchardIds = null,
    string? ImpactToken = null,
    bool? ExpectedOrchardScopesEnabled = null);

public sealed record UpdateVarietyLifecycleRequest(
    DateOnly? EffectiveDate,
    string? RowVersion,
    string? Reason,
    List<CreateLifecycleStageInput>? Stages,
    string? ProtocolName = null,
    string? StandardCode = null,
    string? StandardVersion = null,
    string? TechnicalReference = null,
    ProtocolScopeType ScopeType = ProtocolScopeType.AllVarietyOrchards,
    List<Guid>? DesignatedOrchardIds = null,
    bool PublishImmediately = true,
    string? ApproverTechnicalTitle = null,
    string? ApproverCredentialRef = null,
    string? ChangeSummary = null,
    DateOnly? EffectiveTo = null,
    DateOnly? ReviewOn = null,
    List<Guid>? ExcludedOrchardIds = null,
    string? ImpactToken = null,
    bool? ExpectedOrchardScopesEnabled = null);

public sealed record ReviewProtocolExceptionRequest(
    string? Decision,
    string? ReviewDecisionNote,
    string? ReviewerCredentialRef,
    string? RowVersion = null);
