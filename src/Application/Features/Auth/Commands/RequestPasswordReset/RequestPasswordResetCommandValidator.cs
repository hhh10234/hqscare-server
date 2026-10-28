using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Auth.Commands.RequestPasswordReset;

public sealed class RequestPasswordResetCommandValidator : AbstractValidator<RequestPasswordResetCommand>
{
    public RequestPasswordResetCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.EmailRequired)
                .WithMessage("Email is required.")
            .EmailAddress()
                .WithErrorCode(UserValidationCodes.EmailInvalidFormat)
                .WithMessage("Email format is invalid.")
            .MaximumLength(256)
                .WithErrorCode(UserValidationCodes.EmailTooLong)
                .WithMessage("Email must not exceed 256 characters.");
    }
}
