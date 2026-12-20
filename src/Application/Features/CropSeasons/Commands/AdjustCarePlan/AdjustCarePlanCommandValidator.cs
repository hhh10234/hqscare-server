using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.CropSeasons.Validation;

namespace HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;

public sealed class AdjustCarePlanCommandValidator : AbstractValidator<AdjustCarePlanCommand>
{
    public AdjustCarePlanCommandValidator()
    {
        RuleFor(x => x.CropSeasonId)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.IdRequired)
            .WithMessage("Crop season identifier is required.");

        RuleFor(x => x.CareActionId)
            .NotEmpty()
            .WithErrorCode(AdjustCarePlanValidationCodes.CareActionIdRequired)
            .WithMessage("Care action identifier is required.");

        RuleFor(x => x.AdjustedRule)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustedRuleRequired)
            .WithMessage("Adjusted rule is required.")
            .Must(rule => !string.IsNullOrWhiteSpace(rule))
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustedRuleRequired)
            .WithMessage("Adjusted rule cannot consist only of whitespace.")
            .Must(rule => rule is null || rule.Trim().Length <= CarePlanAdjustment.MaxRuleLength)
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustedRuleTooLong)
            .WithMessage("Adjusted rule cannot exceed 500 characters.");

        RuleFor(x => x.Reason)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(AdjustCarePlanValidationCodes.ReasonRequired)
            .WithMessage("Adjustment reason is required.")
            .Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithErrorCode(AdjustCarePlanValidationCodes.ReasonRequired)
            .WithMessage("Adjustment reason cannot consist only of whitespace.")
            .Must(reason => reason is null || reason.Trim().Length <= CarePlanAdjustment.MaxReasonLength)
            .WithErrorCode(AdjustCarePlanValidationCodes.ReasonTooLong)
            .WithMessage("Adjustment reason cannot exceed 500 characters.");

        RuleFor(x => x.EffectiveDate)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(AdjustCarePlanValidationCodes.EffectiveDateRequired)
            .WithMessage("Effective date is required.")
            .Must(date => !date.HasValue || date.Value != default)
            .WithErrorCode(AdjustCarePlanValidationCodes.EffectiveDateRequired)
            .WithMessage("Effective date is required.");

        RuleFor(x => x.NewCycleIntervalDays)
            .GreaterThan(0)
            .When(x => x.NewCycleIntervalDays.HasValue)
            .WithErrorCode(AdjustCarePlanValidationCodes.NewCycleIntervalDaysPositive)
            .WithMessage("New cycle interval days must be greater than zero.");

        RuleFor(x => x.NewOneTimeDate)
            .Must(date => !date.HasValue || date.Value != default)
            .When(x => x.NewOneTimeDate.HasValue)
            .WithErrorCode(AdjustCarePlanValidationCodes.NewOneTimeDateInvalidValue)
            .WithMessage("New one-time date must be a valid date.");

        RuleFor(x => x)
            .Must(x => !(x.NewCycleIntervalDays.HasValue && x.NewOneTimeDate.HasValue))
            .OverridePropertyName("AdjustmentPayload")
            .WithErrorCode(AdjustCarePlanValidationCodes.AdjustmentPayloadMutuallyExclusive)
            .WithMessage("New cycle interval days and new one-time date cannot both be specified.");

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithErrorCode(CropSeasonValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.")
            .Must(rv => RowVersionHelper.TryParse(rv, out _))
            .WithErrorCode(CropSeasonValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a valid base64 string decoding to 8 bytes.");
    }
}
