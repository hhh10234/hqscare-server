using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;

internal sealed class GetInputCampaignsQueryValidator : AbstractValidator<GetInputCampaignsQuery>
{
    public GetInputCampaignsQueryValidator()
    {
        RuleFor(x => x.Page).NotNull()
            .WithErrorCode(CommonValidationCodes.PageRequired).WithMessage("Page is required.");
        RuleFor(x => x.Page).SetValidator(new InputCoordinationPageValidator()).WithErrorCode(InputCoordinationValidationCodes.InputCampaignPageInvalidValue).OverridePropertyName(string.Empty);
    }
}
