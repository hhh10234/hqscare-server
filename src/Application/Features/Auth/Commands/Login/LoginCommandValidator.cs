using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Auth.Commands.Login;

public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(x => x.Identifier)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdentifierRequired)
                .WithMessage("Identifier is required.");

        When(x => !string.IsNullOrEmpty(x.Identifier) && x.Identifier.Contains('@'), () =>
        {
            RuleFor(x => x.Identifier)
                .EmailAddress()
                    .WithErrorCode(UserValidationCodes.IdentifierInvalidFormat)
                    .WithMessage("Email format is invalid.")
                .MaximumLength(User.MaxEmailLength)
                    .WithErrorCode(UserValidationCodes.IdentifierTooLong)
                    .WithMessage($"Identifier must not exceed {User.MaxEmailLength} characters.");
        });

        When(x => !string.IsNullOrEmpty(x.Identifier) && !x.Identifier.Contains('@'), () =>
        {
            RuleFor(x => x.Identifier)
                .MinimumLength(User.MinUsernameLength)
                    .WithErrorCode(UserValidationCodes.IdentifierTooShort)
                    .WithMessage($"Identifier must be at least {User.MinUsernameLength} characters long.")
                .MaximumLength(User.MaxUsernameLength)
                    .WithErrorCode(UserValidationCodes.IdentifierTooLong)
                    .WithMessage($"Identifier must not exceed {User.MaxUsernameLength} characters.")
                .Matches(@"^[a-zA-Z0-9_.-]+$")
                    .WithErrorCode(UserValidationCodes.IdentifierInvalidFormat)
                    .WithMessage("Identifier can only contain letters, digits, underscores, periods, and hyphens.");
        });

        RuleFor(x => x.Password)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.PasswordRequired)
                .WithMessage("Password is required.");
    }
}
