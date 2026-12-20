using FluentValidation;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.Features.Auth.Commands.Logout;

public sealed class LogoutCommandValidator : AbstractValidator<LogoutCommand>
{
    public LogoutCommandValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty()
                .WithErrorCode(AuthValidationCodes.RefreshTokenRequired)
                .WithMessage("Refresh token is required.");
    }
}
