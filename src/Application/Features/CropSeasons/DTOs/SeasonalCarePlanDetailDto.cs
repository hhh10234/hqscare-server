using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record SeasonalCarePlanDetailDto
{
    public Guid CropSeasonId { get; init; }
    public string SeasonName { get; init; } = string.Empty;
    public string SeasonStatus { get; init; } = string.Empty;
    public Guid VarietyLifecycleId { get; init; }
    public Guid? ProtocolAdoptionId { get; init; }
    public int AppliedLifecycleVersion { get; init; }
    public DateOnly CreatedDate { get; init; }
    public SeasonalCarePlanActiveStageDto? ActiveStage { get; init; }
    public IReadOnlyList<SeasonalCarePlanExpectedCareItemDto> ExpectedCares { get; init; } = [];
    public string RowVersion { get; init; } = string.Empty;
}

public sealed record SeasonalCarePlanActiveStageDto
{
    public Guid StageId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public DateOnly? StartDate { get; init; }
    public DateOnly ExpectedReviewDate { get; init; }
}

public sealed record SeasonalCarePlanExpectedCareItemDto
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
