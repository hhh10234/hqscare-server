using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;

public sealed class UnlockOrchardOwnerCommandValidator : AbstractValidator<UnlockOrchardOwnerCommand>
{
    public UnlockOrchardOwnerCommandValidator()
    {
        RuleFor(x => x.TargetUserId)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");

        RuleFor(x => x.Reason)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.ReasonRequired)
                .WithMessage("Reason is required.")
            .MaximumLength(500)
                .WithErrorCode(UserValidationCodes.ReasonTooLong)
                .WithMessage("Reason must not exceed 500 characters.");
    }
}
