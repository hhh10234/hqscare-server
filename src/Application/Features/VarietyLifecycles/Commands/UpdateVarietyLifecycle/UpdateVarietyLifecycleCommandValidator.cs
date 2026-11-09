using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;

public sealed class UpdateVarietyLifecycleCommandValidator : AbstractValidator<UpdateVarietyLifecycleCommand>
{
    public UpdateVarietyLifecycleCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        RuleFor(x => x.EffectiveDate)
            .NotNull().WithErrorCode(VarietyLifecycleValidationCodes.EffectiveDateRequired);

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.RowVersionRequired)
            .Must(rv => RowVersionHelper.TryParse(rv, out _)).WithErrorCode(VarietyLifecycleValidationCodes.RowVersionInvalid);

        When(x => x.Reason is not null, () =>
        {
            RuleFor(x => x.Reason!)
                .Must(r => r.Trim().Length <= 500).WithErrorCode(VarietyLifecycleValidationCodes.ReasonTooLong);
        });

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
