using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;

public sealed class GetVarietyLifecycleDetailQueryValidator : AbstractValidator<GetVarietyLifecycleDetailQuery>
{
    public GetVarietyLifecycleDetailQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        When(x => x.OrchardId.HasValue, () =>
        {
            RuleFor(x => x.OrchardId!.Value)
                .NotEqual(Guid.Empty)
                .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
        });
    }
}
