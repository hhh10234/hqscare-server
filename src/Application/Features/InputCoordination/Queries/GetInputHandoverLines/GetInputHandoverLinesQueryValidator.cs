using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandoverLines;

internal sealed class GetInputHandoverLinesQueryValidator : AbstractValidator<GetInputHandoverLinesQuery>
{
    public GetInputHandoverLinesQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputHandoverIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Page).NotNull()
            .WithErrorCode(CommonValidationCodes.PageRequired).WithMessage("Page is required.");
        RuleFor(x => x.Page).SetValidator(new InputCoordinationPageValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageInvalidValue).OverridePropertyName(string.Empty);
    }
}
