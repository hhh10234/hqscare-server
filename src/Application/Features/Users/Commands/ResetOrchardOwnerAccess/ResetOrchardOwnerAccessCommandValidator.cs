using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.ResetOrchardOwnerAccess;

internal sealed class ResetOrchardOwnerAccessCommandValidator : AbstractValidator<ResetOrchardOwnerAccessCommand>
{
    public ResetOrchardOwnerAccessCommandValidator()
    {
        RuleFor(x => x.TargetUserId)
            .NotEmpty().WithErrorCode(UserValidationCodes.IdRequired).WithMessage("Target user ID is required.");
        RuleFor(x => x.IdentityVerified)
            .Equal(true).WithErrorCode(UserValidationCodes.IdentityVerifiedRequired)
            .WithMessage("Owner identity verification must be confirmed.");
        RuleFor(x => x.Reason)
            .NotEmpty().WithErrorCode(UserValidationCodes.ReasonRequired).WithMessage("Reason is required.")
            .MaximumLength(500).WithErrorCode(UserValidationCodes.ReasonTooLong).WithMessage("Reason must not exceed 500 characters.");
        RuleFor(x => x.RowVersion)
            .NotEmpty().WithErrorCode(UserValidationCodes.RowVersionRequired).WithMessage("Row version is required.");
    }
}
