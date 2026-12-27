using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.BuyerShipments.Queries.GetShipmentProposal;

public sealed class GetShipmentProposalQueryValidator : AbstractValidator<GetShipmentProposalQuery>
{
    public GetShipmentProposalQueryValidator() => RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
}
