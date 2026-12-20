using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.VarietyLifecycles.Validation;

public sealed class LifecycleStageInputValidator : AbstractValidator<CreateLifecycleStageInput>
{
    public LifecycleStageInputValidator()
    {
        RuleFor(x => x.StageOrder)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid)
            .GreaterThan(0).WithErrorCode(VarietyLifecycleValidationCodes.StageOrderInvalid);

        RuleFor(x => x.StageName)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StageNameRequired)
            .MaximumLength(100).WithErrorCode(VarietyLifecycleValidationCodes.StageNameTooLong);

        When(x => x.Description is not null, () =>
        {
            RuleFor(x => x.Description!)
                .Must(v => v.Trim().Length <= LifecycleStage.MaxDescriptionLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.StageDescriptionTooLong);
        });

        When(x => x.VietGapClauseRef is not null, () =>
        {
            RuleFor(x => x.VietGapClauseRef!)
                .Must(v => v.Trim().Length <= LifecycleStage.MaxVietGapClauseRefLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.VietGapClauseRefTooLong);
        });

        RuleFor(x => x.SeasonalStages)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesNotNull);

        When(x => x.SeasonalStages is not null, () =>
        {
            RuleFor(x => x.SeasonalStages!)
                .Must(seasonal => seasonal.All(ss => ss is not null))
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);

            RuleFor(x => x.SeasonalStages!)
                .Must(seasonal =>
                {
                    var validOrders = seasonal
                        .Where(ss => ss is not null && ss.StageOrder.HasValue)
                        .Select(ss => ss.StageOrder!.Value)
                        .ToList();
                    return validOrders.Count == validOrders.Distinct().Count();
                })
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderDuplicate);

            RuleForEach(x => x.SeasonalStages)
                .Where(ss => ss is not null)
                .SetValidator(new SeasonalStageInputValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesElementRequired);
        });
    }
}

public sealed class SeasonalStageInputValidator : AbstractValidator<CreateSeasonalStageInput>
{
    public SeasonalStageInputValidator()
    {
        RuleFor(x => x.StageOrder)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid)
            .GreaterThan(0).WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageOrderInvalid);

        RuleFor(x => x.StageName)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameRequired)
            .MaximumLength(100).WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStageNameTooLong);

        When(x => x.ExpectedDurationDays.HasValue, () =>
        {
            RuleFor(x => x.ExpectedDurationDays!.Value)
                .GreaterThan(0)
                .WithErrorCode(VarietyLifecycleValidationCodes.ExpectedDurationDaysInvalid);
        });

        When(x => x.Description is not null, () =>
        {
            RuleFor(x => x.Description!)
                .Must(v => v.Trim().Length <= SeasonalStage.MaxDescriptionLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.StageDescriptionTooLong);
        });

        When(x => x.TransitionCriteria is not null, () =>
        {
            RuleFor(x => x.TransitionCriteria!)
                .Must(v => v.Trim().Length <= SeasonalStage.MaxTransitionCriteriaLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.TransitionCriteriaTooLong);
        });

        When(x => x.VietGapClauseRef is not null, () =>
        {
            RuleFor(x => x.VietGapClauseRef!)
                .Must(v => v.Trim().Length <= SeasonalStage.MaxVietGapClauseRefLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.VietGapClauseRefTooLong);
        });

        RuleFor(x => x.CareActions)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.CareActionsNotNull);

        When(x => x.CareActions is not null, () =>
        {
            RuleFor(x => x.CareActions!)
                .Must(actions => actions.All(ca => ca is not null))
                .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);

            RuleForEach(x => x.CareActions)
                .Where(ca => ca is not null)
                .SetValidator(new CareActionInputValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.CareActionsElementRequired);
        });
    }
}

public sealed class CareActionInputValidator : AbstractValidator<CreateCareActionInput>
{
    public CareActionInputValidator()
    {
        RuleFor(x => x.CareType)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.CareTypeRequired)
            .MaximumLength(100).WithErrorCode(VarietyLifecycleValidationCodes.CareTypeTooLong);

        RuleFor(x => x.Recurrence)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid)
            .Must(r => r is "Recurring" or "OneTime").WithErrorCode(VarietyLifecycleValidationCodes.RecurrenceInvalid);

        When(x => x.Recurrence == "Recurring", () =>
        {
            RuleFor(x => x)
                .Must(ca => ca.CycleIntervalDays.HasValue && ca.CycleIntervalDays.Value > 0 && string.IsNullOrEmpty(ca.Milestone))
                .WithErrorCode(VarietyLifecycleValidationCodes.RecurringRuleInvalid);
        });

        When(x => x.Recurrence == "OneTime", () =>
        {
            RuleFor(x => x)
                .Must(ca => !string.IsNullOrWhiteSpace(ca.Milestone) && ca.Milestone.Trim().Length <= 150 && !ca.CycleIntervalDays.HasValue)
                .WithErrorCode(VarietyLifecycleValidationCodes.OneTimeRuleInvalid);
        });

        When(x => x.DefaultQuantity.HasValue, () =>
        {
            RuleFor(x => x.DefaultQuantity)
                .Cascade(CascadeMode.Stop)
                .GreaterThan(0).WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid)
                .LessThanOrEqualTo(99_999_999_999_999.9999m).WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityInvalid)
                .Must(q =>
                {
                    if (q is null || q.Value <= 0 || q.Value > 99_999_999_999_999.9999m)
                    {
                        return true;
                    }

                    return (q.Value * 10000m) == decimal.Truncate(q.Value * 10000m);
                })
                .WithErrorCode(VarietyLifecycleValidationCodes.DefaultQuantityScalePrecision);
        });

        When(x => x.DefaultInputProductId.HasValue, () =>
        {
            RuleFor(x => x.DefaultInputProductId)
                .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.DefaultInputProductIdInvalid);
        });

        RuleFor(x => x.EnforcementLevel)
            .IsInEnum().WithErrorCode(VarietyLifecycleValidationCodes.EnforcementLevelInvalid);

        RuleFor(x => x.AllowedToleranceDays)
            .GreaterThanOrEqualTo(0).WithErrorCode(VarietyLifecycleValidationCodes.AllowedToleranceDaysInvalid);

        When(x => x.VietGapCriterionCode is not null, () =>
        {
            RuleFor(x => x.VietGapCriterionCode!)
                .Must(v => v.Trim().Length <= CareAction.MaxVietGapCriterionCodeLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.VietGapCriterionCodeTooLong);
        });

        When(x => x.RecommendedDosage is not null, () =>
        {
            RuleFor(x => x.RecommendedDosage!)
                .Must(v => v.Trim().Length <= CareAction.MaxRecommendedDosageLength)
                .WithErrorCode(VarietyLifecycleValidationCodes.RecommendedDosageTooLong);
        });

        When(x => x.PreHarvestCutoffDays.HasValue, () =>
        {
            RuleFor(x => x.PreHarvestCutoffDays!.Value)
                .GreaterThanOrEqualTo(0).WithErrorCode(VarietyLifecycleValidationCodes.PreHarvestCutoffDaysInvalid);
        });
    }
}
