using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;

public sealed class GetVarietyLifecycleVersionsQueryValidator : AbstractValidator<GetVarietyLifecycleVersionsQuery>
{
    public GetVarietyLifecycleVersionsQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);
    }
}
