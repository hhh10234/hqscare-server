using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.InputCoordination.Validation;

namespace HQSCare.Application.Features.InputCoordination.Queries.GetSupplierDeliveries;

internal sealed class GetSupplierDeliveriesQueryValidator : PaginatedQueryValidator<GetSupplierDeliveriesQuery>
{
    public GetSupplierDeliveriesQueryValidator()
    {
        RuleFor(x => x.CampaignId).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputCampaignCampaignIdRequired).WithMessage("The target identifier is required.");
    }
}
