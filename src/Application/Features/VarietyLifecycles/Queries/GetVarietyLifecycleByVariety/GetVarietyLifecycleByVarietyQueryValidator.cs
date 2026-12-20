using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;

public sealed class GetVarietyLifecycleByVarietyQueryValidator : AbstractValidator<GetVarietyLifecycleByVarietyQuery>
{
    public GetVarietyLifecycleByVarietyQueryValidator()
    {
        RuleFor(x => x.VarietyId).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);

        When(x => x.OrchardId.HasValue, () =>
        {
            RuleFor(x => x.OrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}
