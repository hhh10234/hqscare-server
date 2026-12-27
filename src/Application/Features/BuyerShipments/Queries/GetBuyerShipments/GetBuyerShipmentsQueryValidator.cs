using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetBuyerShipments;

public sealed class GetBuyerShipmentsQueryValidator : AbstractValidator<GetBuyerShipmentsQuery>
{
    public GetBuyerShipmentsQueryValidator() => RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
}
