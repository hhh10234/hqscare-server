using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.InputCoordination.Validation;

internal sealed class WithdrawDemandInputValidator : AbstractValidator<WithdrawDemandInput>
{
    public WithdrawDemandInputValidator()
    {
        RuleFor(x => x.Reason).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonRequired).WithMessage("Reason is required.");
        RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 500)
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
        RuleFor(x => x.ExpectedVersion).NotEmpty()
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionRequired).WithMessage("The original version is required.");
        RuleFor(x => x.ExpectedVersion).Must(v => v is null || v.Length == 8)
            .WithErrorCode(InputCoordinationValidationCodes.InputDemandExpectedVersionInvalidFormat).WithMessage("Version must contain exactly eight bytes.");
    }
}
