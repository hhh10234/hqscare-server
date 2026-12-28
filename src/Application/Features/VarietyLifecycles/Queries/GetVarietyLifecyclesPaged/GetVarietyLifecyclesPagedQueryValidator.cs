using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;

public sealed class GetVarietyLifecyclesPagedQueryValidator : AbstractValidator<GetVarietyLifecyclesPagedQuery>
{
    public GetVarietyLifecyclesPagedQueryValidator()
    {
        RuleFor(x => x.OrchardId).NotEqual(Guid.Empty)
            .WithErrorCode(VarietyLifecycleValidationCodes.AdoptionOrchardIdInvalid);
    }
}
