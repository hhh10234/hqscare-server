using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.EmailRequired)
                .WithMessage("Email is required.")
            .EmailAddress()
                .WithErrorCode(UserValidationCodes.EmailInvalidFormat)
                .WithMessage("A valid email address is required.");

        RuleFor(x => x.Password)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.PasswordRequired)
                .WithMessage("Password is required.");
    }
}
