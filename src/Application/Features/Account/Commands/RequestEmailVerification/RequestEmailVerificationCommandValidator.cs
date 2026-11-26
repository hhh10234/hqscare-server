using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.RequestEmailVerification;

internal sealed class RequestEmailVerificationCommandValidator : AbstractValidator<RequestEmailVerificationCommand>
{
    public RequestEmailVerificationCommandValidator()
    {
        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(UserValidationCodes.RowVersionRequired).WithMessage("Row version is required.");
    }
}
