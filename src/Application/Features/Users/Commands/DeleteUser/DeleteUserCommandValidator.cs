using FluentValidation;
using HQSCare.Application.Common.Validation;

namespace HQSCare.Application.Features.Users.Commands.DeleteUser;

public sealed class DeleteUserCommandValidator : AbstractValidator<DeleteUserCommand>
{
    public DeleteUserCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty()
                .WithErrorCode(UserValidationCodes.IdRequired)
                .WithMessage("User ID is required.");
    }
}
