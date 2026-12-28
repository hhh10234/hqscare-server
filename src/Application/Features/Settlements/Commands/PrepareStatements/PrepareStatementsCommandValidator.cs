using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Settlements.Commands.PrepareStatements;

public sealed class PrepareStatementsCommandValidator : AbstractValidator<PrepareStatementsCommand>
{
    public PrepareStatementsCommandValidator() => RuleFor(x => x.OutputContractId).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
}
