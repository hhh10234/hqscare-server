using FluentValidation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDelivery;

internal sealed class GetSupplierDeliveryQueryValidator : AbstractValidator<GetSupplierDeliveryQuery>
{
    public GetSupplierDeliveryQueryValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignIdRequired).WithMessage("The target identifier is required.");
    }
}
