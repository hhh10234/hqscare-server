using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetContractAmendments;

public sealed class GetContractAmendmentsQueryValidator : PaginatedQueryValidator<GetContractAmendmentsQuery>
{
    public GetContractAmendmentsQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
    }
}
