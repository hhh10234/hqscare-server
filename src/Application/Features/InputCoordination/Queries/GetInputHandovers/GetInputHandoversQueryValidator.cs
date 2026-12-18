using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetInputHandovers;

internal sealed class GetInputHandoversQueryValidator : PaginatedQueryValidator<GetInputHandoversQuery>
{
    public GetInputHandoversQueryValidator()
    {
        RuleFor(x => x.CampaignId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("An optional target identifier must not be empty.");
        RuleFor(x => x.TargetOrchardId).Must(v => !v.HasValue || v.Value != Guid.Empty)
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignTargetOrchardIdRequired).WithMessage("An optional target identifier must not be empty.");
        RuleFor(x => x.HandoverStatus).IsInEnum()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignHandoverStatusInvalidValue).WithMessage("HandoverStatus is invalid.");
    }
}
