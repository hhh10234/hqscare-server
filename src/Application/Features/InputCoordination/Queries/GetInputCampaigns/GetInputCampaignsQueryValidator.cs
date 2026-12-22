using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputCampaigns;

internal sealed class GetInputCampaignsQueryValidator : PaginatedQueryValidator<GetInputCampaignsQuery>
{
    public GetInputCampaignsQueryValidator()
    {
        RuleFor(x => x.SearchTerm).Must(v => v is null || v.Trim().Length <= 100)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignSearchTermTooLong).WithMessage("SearchTerm must not exceed 100 characters.");
        RuleFor(x => x.Status).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignStatusInvalidValue).WithMessage("Status is invalid.");
        RuleFor(x => x.Mode).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignModeInvalidValue).WithMessage("Mode is invalid.");
    }
}
