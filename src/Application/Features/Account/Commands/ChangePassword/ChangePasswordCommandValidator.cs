using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.ChangePassword;

public sealed class ChangePasswordCommandValidator : AbstractValidator<ChangePasswordCommand>
{
    public ChangePasswordCommandValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.CurrentPasswordRequired)
                .WithMessage("Current password is required.");

        RuleFor(x => x.NewPassword)
            .ApplyPasswordRules(PasswordValidationExtensions.NewPasswordOptions);

        RuleFor(x => x.NewPassword)
            .NotEqual(x => x.CurrentPassword)
                .WithErrorCode(UserValidationCodes.NewPasswordSameAsCurrent)
                .WithMessage("New password must be different from current password.")
            .When(x => !string.IsNullOrEmpty(x.NewPassword));
    }
}
