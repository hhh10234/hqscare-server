using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;

public sealed class CreateOrchardOwnerCommandValidator : AbstractValidator<CreateOrchardOwnerCommand>
{
    public CreateOrchardOwnerCommandValidator()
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

        RuleFor(x => x.FullName)
            .ApplyFullNameRules();

        RuleFor(x => x.PhoneNumber)
            .ApplyPhoneNumberRules(x => x.PhoneNumber);

        RuleFor(x => x.InitialPassword)
            .ApplyPasswordRules();

        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard ID is required.");
    }
}
