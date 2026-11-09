using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;

public sealed class ToggleOrchardOwnerStatusCommandValidator : AbstractValidator<ToggleOrchardOwnerStatusCommand>
{
    public ToggleOrchardOwnerStatusCommandValidator()
    {
        RuleFor(x => x.TargetUserId)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");

        RuleFor(x => x.IsActive)
            .NotNull()
                .WithErrorCode(UserValidationCodes.IsActiveRequired)
                .WithMessage("Active status is required.");

        RuleFor(x => x.Reason)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.ReasonRequired)
                .WithMessage("Reason is required when deactivating an account.")
                .When(x => x.IsActive == false)
            .MaximumLength(500)
                .WithErrorCode(UserValidationCodes.ReasonTooLong)
                .WithMessage("Reason must not exceed 500 characters.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.RowVersionRequired)
                .WithMessage("Row version is required.");
    }
}
