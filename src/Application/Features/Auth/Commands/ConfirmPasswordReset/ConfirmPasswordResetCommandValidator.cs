using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmPasswordReset;

public sealed class ConfirmPasswordResetCommandValidator : AbstractValidator<ConfirmPasswordResetCommand>
{
    public ConfirmPasswordResetCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.EmailRequired)
                .WithMessage("Email is required.")
            .EmailAddress()
                .WithErrorCode(UserValidationCodes.EmailInvalidFormat)
                .WithMessage("Email format is invalid.")
            .MaximumLength(256)
                .WithErrorCode(UserValidationCodes.EmailTooLong)
                .WithMessage("Email must not exceed 256 characters.");

        RuleFor(x => x.Code)
            .NotEmpty()
                .WithErrorCode(AuthValidationCodes.PasswordResetCodeRequired)
                .WithMessage("Password reset code is required.")
            .Matches(@"^\d{6}$")
                .WithErrorCode(AuthValidationCodes.PasswordResetCodeInvalidFormat)
                .WithMessage("Password reset code must be exactly 6 digits.");

        RuleFor(x => x.NewPassword)
            .ApplyPasswordRules(PasswordValidationExtensions.NewPasswordOptions);
    }
}
