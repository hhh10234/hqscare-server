using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Settlements.Queries.GetContractStatements;

public sealed class GetContractStatementsQueryValidator : AbstractValidator<GetContractStatementsQuery>
{
    public GetContractStatementsQueryValidator() => RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
}
