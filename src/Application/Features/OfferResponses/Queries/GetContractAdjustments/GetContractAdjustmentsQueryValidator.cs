using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAdjustments;

public sealed class GetContractAdjustmentsQueryValidator : AbstractValidator<GetContractAdjustmentsQuery>
{
    public GetContractAdjustmentsQueryValidator()
    {
        RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
    }
}
