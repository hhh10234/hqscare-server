using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAllocations;

public sealed class GetContractAllocationsQueryValidator : AbstractValidator<GetContractAllocationsQuery>
{
    public GetContractAllocationsQueryValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
    }
}
