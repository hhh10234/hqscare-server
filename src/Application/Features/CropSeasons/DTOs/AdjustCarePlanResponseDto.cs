using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record AdjustCarePlanResponseDto
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _newRowVersion = string.Empty;

    public Guid AdjustmentId { get; init; }
    public Guid CropSeasonId { get; init; }
    public Guid CareActionId { get; init; }
    public Guid TargetStageId { get; init; }
    public string BaselineRuleSnapshot { get; init; } = "{}";
    public string OriginalRule { get; init; } = string.Empty;
    public string AdjustedRule { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public DateOnly EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string Status { get; init; } = string.Empty;
    public CarePlanDeviationClassification DeviationClassification { get; init; }
    public CarePlanAdjustmentApprovalStatus ApprovalStatus { get; init; }
    public PhiDecisionDto PhiDecision { get; init; } = new(true, false, []);
    public DateTimeOffset? AppliedAt { get; init; }
    public DateOnly? AppliedExpectedDate { get; init; }
    public DateOnly? AnchorVerifiedDate { get; init; }

    public string NewRowVersion
    {
        get => _rowVersionProvider is null ? _newRowVersion : _rowVersionProvider();
        init => _newRowVersion = value;
    }

    public AdjustCarePlanResponseDto()
    {
    }

    public AdjustCarePlanResponseDto(Func<string> rowVersionProvider)
    {
        _rowVersionProvider = rowVersionProvider;
    }
}
