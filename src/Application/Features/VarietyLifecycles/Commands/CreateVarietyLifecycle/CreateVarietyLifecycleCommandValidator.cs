using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

public sealed class CreateVarietyLifecycleCommandValidator : AbstractValidator<CreateVarietyLifecycleCommand>
{
    public CreateVarietyLifecycleCommandValidator()
    {
        RuleFor(x => x.VarietyId)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired)
            .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        RuleFor(x => x.EffectiveDate)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);

        RuleFor(x => x.Stages)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.StagesRequired);

        When(x => x.Stages is not null, () =>
        {
            RuleFor(x => x.Stages!)
                .Must(stages => stages.All(s => s is not null))
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);

            RuleFor(x => x.Stages!)
                .Must(stages => stages.Any(s => s is not null && s.SeasonalStages is not null && s.SeasonalStages.Count > 0))
                .WithErrorCode(VarietyLifecycleValidationCodes.SeasonalStagesRequired);

            RuleFor(x => x.Stages!)
                .Must(stages =>
                {
                    var validOrders = stages
                        .Where(s => s is not null && s.StageOrder.HasValue)
                        .Select(s => s.StageOrder!.Value)
                        .ToList();
                    return validOrders.Count == validOrders.Distinct().Count();
                })
                .WithErrorCode(VarietyLifecycleValidationCodes.StageOrderDuplicate);

            RuleForEach(x => x.Stages)
                .Where(s => s is not null)
                .SetValidator(new LifecycleStageInputValidator())
                .WithErrorCode(VarietyLifecycleValidationCodes.StagesElementRequired);
        });
    }
}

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

        When(x => x.DefaultInventoryItemId.HasValue, () =>
        {
            RuleFor(x => x.DefaultInventoryItemId)
                .NotEqual(Guid.Empty).WithErrorCode(VarietyLifecycleValidationCodes.DefaultInventoryItemIdInvalid);
        });
    }
}
