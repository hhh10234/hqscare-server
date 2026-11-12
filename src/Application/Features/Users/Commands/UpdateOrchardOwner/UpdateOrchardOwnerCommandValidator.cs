using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;

public sealed class UpdateOrchardOwnerCommandValidator : AbstractValidator<UpdateOrchardOwnerCommand>
{
    public UpdateOrchardOwnerCommandValidator()
    {
        RuleFor(x => x.TargetUserId)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");

        RuleFor(x => x.FullName)
            .ApplyFullNameRules();

        RuleFor(x => x.PhoneNumber)
            .ApplyRequiredPhoneNumberRules();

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

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotNull()
                .WithErrorCode(UserValidationCodes.RowVersionRequired)
                .WithMessage("Row version is required.")
            .Must(x => x != null && x.Length > 0)
                .WithErrorCode(UserValidationCodes.RowVersionRequired)
                .WithMessage("Row version is required.");
    }
}
