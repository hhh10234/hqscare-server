using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.VarietyLifecycles.Contracts;

public sealed record ProtocolExceptionItemResponse
{
    public Guid AdjustmentId { get; init; }
    public Guid CropSeasonId { get; init; }
    public string SeasonRowVersion { get; init; } = string.Empty;
    public string SeasonName { get; init; } = string.Empty;
    public Guid MemberOrchardId { get; init; }
    public string OrchardName { get; init; } = string.Empty;
    public string OwnerFullName { get; init; } = string.Empty;
    public Guid VarietyId { get; init; }
    public string VarietyName { get; init; } = string.Empty;
    public Guid CareActionId { get; init; }
    public string CareType { get; init; } = string.Empty;
    public CareEnforcementLevel EnforcementLevel { get; init; }
    public string BaselineRuleSnapshot { get; init; } = "{}";
    public string OriginalRule { get; init; } = string.Empty;
    public string AdjustedRule { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DateOnly EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public CarePlanDeviationClassification DeviationClassification { get; init; }
    public CarePlanAdjustmentApprovalStatus ApprovalStatus { get; init; }
    public PhiDecisionResponse PhiDecision { get; init; } = new(true, false, []);
    public DateTimeOffset? ReviewedAt { get; init; }
    public string? ReviewerCredentialRef { get; init; }
    public string? ReviewDecisionNote { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record ProtocolExceptionReviewResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _seasonRowVersion = string.Empty;

    public Guid AdjustmentId { get; init; }
    public Guid CropSeasonId { get; init; }
    public CarePlanAdjustmentApprovalStatus ApprovalStatus { get; init; }
    public CarePlanAdjustmentStatus AdjustmentStatus { get; init; }
    public PhiDecisionResponse PhiDecision { get; init; } = new(true, false, []);
    public DateTimeOffset? AppliedAt { get; init; }
    public DateOnly? AppliedExpectedDate { get; init; }
    public string ReviewerCredentialRef { get; init; } = string.Empty;
    public string ReviewDecisionNote { get; init; } = string.Empty;
    public DateTimeOffset ReviewedAt { get; init; }

    public string SeasonRowVersion
    {
        get => _rowVersionProvider is null ? _seasonRowVersion : _rowVersionProvider();
        init => _seasonRowVersion = value;
    }

    public ProtocolExceptionReviewResponse()
    {
    }

    public ProtocolExceptionReviewResponse(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
