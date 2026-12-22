using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetMyInputDemands;

internal sealed class GetMyInputDemandsQueryValidator : PaginatedQueryValidator<GetMyInputDemandsQuery>
{
    public GetMyInputDemandsQueryValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.CampaignItemId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignItemIdRequired).WithMessage("An optional target identifier must not be empty.");
        RuleFor(x => x.TargetOrchardId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired).WithMessage("An optional target identifier must not be empty.");
    }
}
