using FluentValidation;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVarietyStatus;

internal sealed class UpdateVarietyStatusCommandValidator : AbstractValidator<UpdateVarietyStatusCommand>
{
    public UpdateVarietyStatusCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.IdRequired)
            .WithMessage("Variety identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(VarietyValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.IsActive).NotNull()
            .WithErrorCode(VarietyValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
