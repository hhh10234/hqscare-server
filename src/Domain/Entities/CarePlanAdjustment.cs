using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class CarePlanAdjustment : BaseEntity
{
    public static class SafeFailureCodes
    {
        public const string TransientDatabaseError = "TransientDatabaseError";
        public const string TransientTimeout = "TransientTimeout";
        public const string UnexpectedProcessingError = "UnexpectedProcessingError";
        public const string InvalidAdjustmentState = "InvalidAdjustmentState";
        public const string CareActionNotFound = "CareActionNotFound";
        public const string TargetStageMismatch = "TargetStageMismatch";
    }

    private static readonly HashSet<string> _allowedFailureCodes = new(StringComparer.Ordinal)
    {
        SafeFailureCodes.TransientDatabaseError,
        SafeFailureCodes.TransientTimeout,
        SafeFailureCodes.UnexpectedProcessingError,
        SafeFailureCodes.InvalidAdjustmentState,
        SafeFailureCodes.CareActionNotFound,
        SafeFailureCodes.TargetStageMismatch
    };

    private CarePlanAdjustment()
    {
    }

    private CarePlanAdjustment(
        Guid id,
        Guid seasonalCarePlanId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null,
        Guid targetCropSeasonStageId = default,
        DateOnly? newOneTimeDate = null,
        CarePlanAdjustmentStatus status = CarePlanAdjustmentStatus.Pending)
        : base(id)
    {
        SeasonalCarePlanId = seasonalCarePlanId;
        CareActionId = careActionId;
        OriginalRule = originalRule.Trim();
        AdjustedRule = adjustedRule.Trim();
        Reason = reason.Trim();
        EffectiveDate = effectiveDate;
        NewCycleIntervalDays = newCycleIntervalDays;
        LastTaskVerifiedDate = lastTaskVerifiedDate;
        TargetCropSeasonStageId = targetCropSeasonStageId;
        NewOneTimeDate = newOneTimeDate;
        Status = status;
        FailureCount = 0;
    }

    public const int MaxReasonLength = 500;
    public const int MaxRuleLength = 500;
    public const int MaxErrorMessageLength = 100;
    public const int MaxFailureAttempts = 3;

    public Guid SeasonalCarePlanId { get; private set; }

    public Guid CareActionId { get; private set; }

    public string OriginalRule { get; private set; } = string.Empty;

    public string AdjustedRule { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DateOnly EffectiveDate { get; private set; }

    public int? NewCycleIntervalDays { get; private set; }

    public DateOnly? LastTaskVerifiedDate { get; private set; }

    public Guid TargetCropSeasonStageId { get; private set; }

    public DateOnly? NewOneTimeDate { get; private set; }

    public CarePlanAdjustmentStatus Status { get; private set; } = CarePlanAdjustmentStatus.Pending;

    public DateTimeOffset? AppliedAt { get; private set; }

    public DateOnly? AppliedExpectedDate { get; private set; }

    public DateOnly? AnchorVerifiedDate { get; private set; }

    public int FailureCount { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public string? ErrorMessage { get; private set; }

    internal bool IsLegacyNonReceipt { get; private set; }

    internal bool LegacyScheduleApplied { get; private set; }

    public SeasonalCarePlan? SeasonalCarePlan { get; private set; }

    public CareAction? CareAction { get; private set; }

    internal static CarePlanAdjustment Create(
        Guid seasonalCarePlanId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null,
        Guid targetCropSeasonStageId = default,
        DateOnly? newOneTimeDate = null,
        CarePlanAdjustmentStatus status = CarePlanAdjustmentStatus.Pending,
        bool isLegacyNonReceipt = false)
    {
        return new CarePlanAdjustment(
            Guid.NewGuid(),
            seasonalCarePlanId,
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            newCycleIntervalDays,
            lastTaskVerifiedDate,
            targetCropSeasonStageId,
            newOneTimeDate,
            status)
        {
            IsLegacyNonReceipt = isLegacyNonReceipt
        };
    }

    internal void AssignLegacyTargetStage(Guid targetCropSeasonStageId)
    {
        if (IsLegacyNonReceipt && TargetCropSeasonStageId == Guid.Empty)
        {
            TargetCropSeasonStageId = targetCropSeasonStageId;
        }
    }

    internal void MarkLegacyScheduleApplied()
    {
        LegacyScheduleApplied = true;
    }

    internal Result MarkApplied(DateOnly appliedExpectedDate, DateOnly? anchorVerifiedDate, DateTimeOffset appliedAt)
    {
        if (Status != CarePlanAdjustmentStatus.Pending || IsLegacyNonReceipt || LegacyScheduleApplied)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentStatusTransition);
        }

        if (appliedAt == default)
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        Status = CarePlanAdjustmentStatus.Applied;
        AppliedExpectedDate = appliedExpectedDate;
        AnchorVerifiedDate = anchorVerifiedDate;
        AppliedAt = appliedAt.ToUniversalTime();
        NextAttemptAt = null;
        ErrorMessage = null;
        return Result.Success();
    }

    public Result MarkSuperseded(string reason)
    {
        if (Status != CarePlanAdjustmentStatus.Pending || IsLegacyNonReceipt || LegacyScheduleApplied)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentStatusTransition);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(CropSeasonErrors.AdjustmentReasonRequired);
        }

        var trimmed = reason.Trim();
        if (trimmed.Length > MaxErrorMessageLength || trimmed.Contains('\r') || trimmed.Contains('\n'))
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        Status = CarePlanAdjustmentStatus.Superseded;
        ErrorMessage = trimmed;
        NextAttemptAt = null;
        return Result.Success();
    }

    public Result MarkFailed(string errorCode, DateTimeOffset nextAttemptAt)
    {
        if (Status != CarePlanAdjustmentStatus.Pending || IsLegacyNonReceipt || LegacyScheduleApplied)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentStatusTransition);
        }

        if (nextAttemptAt == default)
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        if (string.IsNullOrWhiteSpace(errorCode) || !_allowedFailureCodes.Contains(errorCode.Trim()))
        {
            return Result.Failure(CropSeasonErrors.InvalidFailureErrorCode);
        }

        FailureCount++;
        if (FailureCount >= MaxFailureAttempts)
        {
            Status = CarePlanAdjustmentStatus.Failed;
        }

        ErrorMessage = errorCode.Trim();
        NextAttemptAt = nextAttemptAt.ToUniversalTime();
        return Result.Success();
    }
}
