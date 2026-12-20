using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.InputProducts.Validation;

namespace HQSCare.Application.Features.InputProducts.Commands.DeleteInputProduct;

internal sealed class DeleteInputProductCommandValidator : AbstractValidator<DeleteInputProductCommand>
{
    public DeleteInputProductCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.IdRequired)
            .WithMessage("Input product identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(InputProductValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => RowVersionHelper.TryParse(value, out _))
            .WithErrorCode(InputProductValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must be a base64 string of exactly eight bytes.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }
}
