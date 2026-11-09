using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Account.Commands.RequestRecoveryEmailChange;

internal sealed class RequestRecoveryEmailChangeCommandValidator : AbstractValidator<RequestRecoveryEmailChangeCommand>
{
    public RequestRecoveryEmailChangeCommandValidator()
    {
        RuleFor(x => x.Email).ApplyEmailRules();
        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(UserValidationCodes.RowVersionRequired).WithMessage("Row version is required.");
    }
}
