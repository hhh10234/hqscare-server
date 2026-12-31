using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Contracts;

public sealed record CareActionResponse
{
    public Guid Id { get; init; }
    public string CareType { get; init; } = string.Empty;
    public CareActionRecurrence Recurrence { get; init; }
    public int? CycleIntervalDays { get; init; }
    public string? Milestone { get; init; }
    public string? Instructions { get; init; }
    public Guid? DefaultInputProductId { get; init; }
    public string? DefaultInputProductName { get; init; }
    public string? DefaultInputProductRegistrationCode { get; init; }
    public VietGapPermittedStatus? DefaultInputProductVietGapStatus { get; init; }
    public int? PreHarvestIntervalDays { get; init; }
    public decimal? DefaultQuantity { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; }
    public string? VietGapCriterionCode { get; init; }
    public int AllowedToleranceDays { get; init; }
    public string? RecommendedDosage { get; init; }
    public int? PreHarvestCutoffDays { get; init; }
    public string? ProtocolProductBasis { get; init; }
}

public sealed record CreateVarietyLifecycleResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public bool IsCurrent { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public CreateVarietyLifecycleResponse()
    {
    }

    public CreateVarietyLifecycleResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record LifecycleStageResponse
{
    public Guid Id { get; init; }
    public int StageOrder { get; init; }
    public string StageName { get; init; } = string.Empty;
    public string? TechnicalGuidance { get; init; }
    public string? Description { get; init; }
    public string? VietGapClauseRef { get; init; }
    public IReadOnlyList<SeasonalStageResponse> SeasonalStages { get; init; } = [];
}

public sealed record SeasonalStageResponse
{
    public Guid Id { get; init; }
    public int StageOrder { get; init; }
    public string StageName { get; init; } = string.Empty;
    public int? ExpectedDurationDays { get; init; }
    public string? Description { get; init; }
    public string? TransitionCriteria { get; init; }
    public string? VietGapClauseRef { get; init; }
    public IReadOnlyList<CareActionResponse> CareActions { get; init; } = [];
}

public sealed record VarietyLifecycleDetailResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public DateOnly? ReviewOn { get; init; }
    public Guid? BaseLifecycleId { get; init; }
    public bool OrchardScopesEnabled { get; init; }
    public bool CanRevise { get; init; }
    public string? Availability { get; init; }
    public bool IsCurrent { get; init; }
    public bool CanSelectForNewSeason { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string StandardCode { get; init; } = string.Empty;
    public string StandardVersion { get; init; } = string.Empty;
    public string? TechnicalReference { get; init; }
    public ProtocolScopeType ScopeType { get; init; }
    public string? ApproverFullName { get; init; }
    public string? ApproverTechnicalTitle { get; init; }
    public string? ApproverCredentialRef { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public string? ChangeSummary { get; init; }
    public DateTimeOffset? CurrentOrchardAssignedAt { get; init; }
    public Guid? CurrentOrchardAdoptionId { get; init; }
    public ProtocolAdoptionStatus? CurrentOrchardAdoptionStatus { get; init; }
    public ProtocolAcknowledgmentSource? CurrentOrchardAcknowledgmentSource { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }
    public IReadOnlyList<ProtocolAdoptionSummaryResponse> Adoptions { get; init; } = [];
    public IReadOnlyList<ProtocolOrchardScopeResponse> ScopeRows { get; init; } = [];
    public IReadOnlyList<LifecycleStageResponse> Stages { get; init; } = [];

    public VarietyLifecycleDetailResponse()
    {
    }

    public VarietyLifecycleDetailResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record VarietyLifecycleSummaryResponse
{
    public bool CanSelectForNewSeason { get; init; }
    public Guid Id { get; init; }
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public string FruitTypeName { get; init; } = string.Empty;
    public string ProtocolCode { get; init; } = string.Empty;
    public string ProtocolName { get; init; } = string.Empty;
    public int CurrentVersion { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public DateOnly? ReviewOn { get; init; }
    public string? Availability { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string StandardCode { get; init; } = string.Empty;
    public ProtocolScopeType ScopeType { get; init; }
    public int AdoptedOrchardCount { get; init; }
    public int TotalAssignedOrchardCount { get; init; }
    public int StageCount { get; init; }
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record VarietyLifecycleVersionResponse
{
    public Guid Id { get; init; }
    public string ProtocolCode { get; init; } = string.Empty;
    public int Version { get; init; }
    public DateOnly EffectiveDate { get; init; }
    public DateOnly? EffectiveTo { get; init; }
    public Guid? BaseLifecycleId { get; init; }
    public string? Availability { get; init; }
    public bool IsCurrent { get; init; }
    public ProtocolLifecycleStatus Status { get; init; }
    public string? ChangeSummary { get; init; }
    public string? ApproverFullName { get; init; }
    public string? ApproverTechnicalTitle { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}
