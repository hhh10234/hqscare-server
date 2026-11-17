using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;

internal sealed class GetInputHandoversQueryValidator : AbstractValidator<GetInputHandoversQuery>
{
    public GetInputHandoversQueryValidator()
    {
        RuleFor(x => x.Page).NotNull()
            .WithErrorCode(CommonValidationCodes.PageRequired).WithMessage("Page is required.");
        RuleFor(x => x.Page).SetValidator(new InputCoordinationPageValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageInvalidValue).OverridePropertyName(string.Empty);
    }
}
