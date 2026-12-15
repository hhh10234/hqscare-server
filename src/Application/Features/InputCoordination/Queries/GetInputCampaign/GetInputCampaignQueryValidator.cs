using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaign;

internal sealed class GetInputCampaignQueryValidator : AbstractValidator<GetInputCampaignQuery>
{
    public GetInputCampaignQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignIdRequired).WithMessage("The target identifier is required.");
    }
}
