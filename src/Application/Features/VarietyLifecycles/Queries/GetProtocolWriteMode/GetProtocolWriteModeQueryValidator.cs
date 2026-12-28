using FluentValidation;
using HQSCare.Application.Features.VarietyLifecycles.Validation;

namespace HQSCare.Application.Features.VarietyLifecycles.Queries.GetProtocolWriteMode;

public sealed class GetProtocolWriteModeQueryValidator : AbstractValidator<GetProtocolWriteModeQuery>
{
    public GetProtocolWriteModeQueryValidator()
    {
        RuleFor(x => x.VarietyId).NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.VarietyIdRequired);
    }
}
