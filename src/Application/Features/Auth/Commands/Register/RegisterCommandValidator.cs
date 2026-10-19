using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Auth.Commands.Register;

public sealed class RegisterCommandValidator : AbstractValidator<RegisterCommand>
{
    public RegisterCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.EmailRequired)
                .WithMessage("Email is required.")
            .EmailAddress()
                .WithErrorCode(UserValidationCodes.EmailInvalidFormat)
                .WithMessage("A valid email address is required.")
            .MaximumLength(User.MaxEmailLength)
                .WithErrorCode(UserValidationCodes.EmailTooLong)
                .WithMessage($"Email must not exceed {User.MaxEmailLength} characters.");

        RuleFor(x => x.Password)
            .ApplyPasswordRules();

        RuleFor(x => x.FullName)
            .ApplyFullNameRules();

        RuleFor(x => x.PhoneNumber)
            .ApplyPhoneNumberRules(x => x.PhoneNumber);
    }
}
