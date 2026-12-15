using FluentValidation;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Commands.UpdateInputProductStatus;

internal sealed class UpdateInputProductStatusCommandValidator : AbstractValidator<UpdateInputProductStatusCommand>
{
    public UpdateInputProductStatusCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.IdRequired)
            .WithMessage("Input product identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(InputProductValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.IsActive).NotNull()
            .WithErrorCode(InputProductValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
