using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.RequestOrchardOwnerEmailChange;

internal sealed class RequestOrchardOwnerEmailChangeCommandValidator : AbstractValidator<RequestOrchardOwnerEmailChangeCommand>
{
    public RequestOrchardOwnerEmailChangeCommandValidator()
    {
        RuleFor(x => x.TargetUserId).NotEmpty()
            .WithErrorCode(UserValidationCodes.IdRequired).WithMessage("User ID is required.");
        RuleFor(x => x.Email).ApplyEmailRules();
        RuleFor(x => x.Reason)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.ReasonRequired)
                .WithMessage("Reason is required when initiating an email change.")
            .MaximumLength(500)
                .WithErrorCode(UserValidationCodes.ReasonTooLong)
                .WithMessage("Reason must not exceed 500 characters.");
        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(UserValidationCodes.RowVersionRequired).WithMessage("Row version is required.");
    }
}
