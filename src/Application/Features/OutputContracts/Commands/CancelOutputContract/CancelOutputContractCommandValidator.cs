using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts.Validation;

namespace HQSCare.Application.Features.OutputContracts.Commands.CancelOutputContract;

public sealed class CancelOutputContractCommandValidator : AbstractValidator<CancelOutputContractCommand>
{
    public CancelOutputContractCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithErrorCode(FulfillmentValidationCodes.ContractIdRequired);
        RuleFor(x => x.RowVersion).NotEmpty().WithErrorCode(OutputContractValidationCodes.RowVersionRequired);
        RuleFor(x => x.Reason).Must(reason => !string.IsNullOrWhiteSpace(reason))
            .WithMessage("A closure reason is required.").WithErrorCode(OutputContractValidationCodes.ReasonRequired);
        RuleFor(x => x.Reason).MaximumLength(500).WithErrorCode(OutputContractValidationCodes.ReasonTooLong);
    }
}
