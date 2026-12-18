using FluentValidation;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.Features.Auth.Commands.ConfirmAccessReset;

public sealed class ConfirmAccessResetCommandValidator : AbstractValidator<ConfirmAccessResetCommand>
{
    public ConfirmAccessResetCommandValidator()
    {
        RuleFor(x => x.Token)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
                .WithErrorCode(AuthValidationCodes.AccessResetTokenRequired)
                .WithMessage("Access reset token is required.")
            .Must(token => AccessResetToken.TryParse(token, out _))
                .WithErrorCode(AuthValidationCodes.AccessResetTokenInvalidFormat)
                .WithMessage("Access reset token format is invalid.");

        RuleFor(x => x.NewPassword)
            .ApplyPasswordRules(PasswordValidationExtensions.NewPasswordOptions);
    }
}
