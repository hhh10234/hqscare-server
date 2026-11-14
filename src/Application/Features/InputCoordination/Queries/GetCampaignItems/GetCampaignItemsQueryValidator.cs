using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetCampaignItems;

internal sealed class GetCampaignItemsQueryValidator : AbstractValidator<GetCampaignItemsQuery>
{
    public GetCampaignItemsQueryValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Page).NotNull()
            .WithErrorCode(CommonValidationCodes.PageRequired).WithMessage("Page is required.");
        RuleFor(x => x.Page).SetValidator(new InputCoordinationPageValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageInvalidValue).OverridePropertyName(string.Empty);
    }
}
