using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Username)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.UsernameRequired)
                .WithMessage("Username is required.")
            .MinimumLength(User.MinUsernameLength)
                .WithErrorCode(UserValidationCodes.UsernameTooShort)
                .WithMessage($"Username must be at least {User.MinUsernameLength} characters long.")
            .MaximumLength(User.MaxUsernameLength)
                .WithErrorCode(UserValidationCodes.UsernameTooLong)
                .WithMessage($"Username must not exceed {User.MaxUsernameLength} characters.")
            .Matches(@"^[a-zA-Z0-9_.-]+$")
                .WithErrorCode(UserValidationCodes.UsernameInvalidFormat)
                .WithMessage("Username can only contain letters, digits, underscores, periods, and hyphens.");

        RuleFor(x => x.Password)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.PasswordRequired)
                .WithMessage("Password is required.");
    }
}
