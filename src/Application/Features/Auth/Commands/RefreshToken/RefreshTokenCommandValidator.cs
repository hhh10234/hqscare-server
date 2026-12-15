using FluentValidation;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.Features.Auth.Commands.RefreshToken;

public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
{
    public RefreshTokenCommandValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty()
                .WithErrorCode(AuthValidationCodes.RefreshTokenRequired)
                .WithMessage("Refresh token is required.");
    }
}
