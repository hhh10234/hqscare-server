using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.ConfirmEmailVerification;

internal sealed class ConfirmEmailVerificationCommandValidator : AbstractValidator<ConfirmEmailVerificationCommand>
{
    public ConfirmEmailVerificationCommandValidator()
    {
        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(UserValidationCodes.RowVersionRequired).WithMessage("Row version is required.");
        RuleFor(x => x.Code).NotEmpty()
            .WithErrorCode(UserValidationCodes.CodeRequired).WithMessage("Verification code is required.")
            .Matches(@"^[0-9]{6}$")
            .WithErrorCode(UserValidationCodes.CodeInvalidFormat).WithMessage("Verification code must contain six digits.");
    }
}
