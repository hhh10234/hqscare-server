using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record ApplySeasonalCarePlanResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid CropSeasonId { get; init; }
    public Guid PlanId { get; init; }
    public int LifecycleVersion { get; init; }
    public DateOnly AppliedDate { get; init; }
    public CropSeasonStageResponse ActiveStage { get; init; } = null!;
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public string RowVersion
    {
        get => _rowVersionProvider is null ? _rowVersion : _rowVersionProvider();
        init => _rowVersion = value;
    }

    public ApplySeasonalCarePlanResponse()
    {
    }

    public ApplySeasonalCarePlanResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}

public sealed record ExpectedCareResponse
{
    public Guid ExpectedCareId { get; init; }
    public Guid CareActionId { get; init; }
    public string CareType { get; init; } = string.Empty;
    public string Recurrence { get; init; } = string.Empty;
    public DateOnly ExpectedDate { get; init; }
    public Guid? PendingCareTaskId { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; } = CareEnforcementLevel.Mandatory;
    public Guid? AssignedOwnerUserId { get; init; }
    public DateOnly DueWindowStart { get; init; }
    public DateOnly DueWindowEnd { get; init; }
    public ExpectedCareComplianceStatus ComplianceStatus { get; init; } = ExpectedCareComplianceStatus.Planned;
}

public sealed record SeasonalCarePlanDetailResponse
{
    public Guid CropSeasonId { get; init; }
    public string SeasonName { get; init; } = string.Empty;
    public string SeasonStatus { get; init; } = string.Empty;
    public Guid VarietyLifecycleId { get; init; }
    public Guid? ProtocolAdoptionId { get; init; }
    public int AppliedLifecycleVersion { get; init; }
    public DateOnly CreatedDate { get; init; }
    public SeasonalCarePlanActiveStageResponse? ActiveStage { get; init; }
    public IReadOnlyList<SeasonalCarePlanExpectedCareItemResponse> ExpectedCares { get; init; } = [];
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record SeasonalCarePlanActiveStageResponse
{
    public Guid StageId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public DateOnly? StartDate { get; init; }
    public DateOnly ExpectedReviewDate { get; init; }
}

public sealed record SeasonalCarePlanExpectedCareItemResponse
{
    public Guid ExpectedCareId { get; init; }
    public Guid CareActionId { get; init; }
    public string ActionName { get; init; } = string.Empty;
    public string ActionType { get; init; } = string.Empty;
    public DateOnly ExpectedDate { get; init; }
    public Guid? PendingCareTaskId { get; init; }
    public int? CycleIntervalDays { get; init; }
    public bool IsOverdue { get; init; }
    public CareEnforcementLevel EnforcementLevel { get; init; } = CareEnforcementLevel.Mandatory;
    public Guid? AssignedOwnerUserId { get; init; }
    public DateOnly DueWindowStart { get; init; }
    public DateOnly DueWindowEnd { get; init; }
    public ExpectedCareComplianceStatus ComplianceStatus { get; init; } = ExpectedCareComplianceStatus.Planned;
}
