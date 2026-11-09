using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.UpdateProfile;

public sealed class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator()
    {
        RuleFor(x => x.FullName)
            .ApplyFullNameRules();

        RuleFor(x => x.PhoneNumber == null ? null : x.PhoneNumber.Trim())
            .ApplyPhoneNumberRules(x => x.PhoneNumber)
            .OverridePropertyName(nameof(UpdateProfileCommand.PhoneNumber));

        RuleFor(x => x.RowVersion)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .WithErrorCode(UserValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.")
            .NotEmpty()
            .WithErrorCode(UserValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
    }
}
