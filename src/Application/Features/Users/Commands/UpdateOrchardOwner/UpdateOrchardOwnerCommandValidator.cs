using FluentValidation;
using HQSCare.Application.Common.Validation;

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
