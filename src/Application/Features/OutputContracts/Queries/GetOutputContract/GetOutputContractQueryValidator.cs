using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.OutputContracts.Queries.GetOutputContract;

public sealed class GetOutputContractQueryValidator : AbstractValidator<GetOutputContractQuery>
{
    public GetOutputContractQueryValidator() =>
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
}
