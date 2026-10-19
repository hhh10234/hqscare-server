using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.UpdateUserStatus;

public sealed class UpdateUserStatusCommandValidator : AbstractValidator<UpdateUserStatusCommand>
{
    public UpdateUserStatusCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");

        RuleFor(x => x.IsActive)
            .NotNull()
                .WithErrorCode(UserValidationCodes.IsActiveRequired)
                .WithMessage("Active status is required.");
    }
}
