using FluentValidation;
using HQSCare.Application.Features.FruitTypes.Validation;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitTypeStatus;

internal sealed class UpdateFruitTypeStatusCommandValidator : AbstractValidator<UpdateFruitTypeStatusCommand>
{
    public UpdateFruitTypeStatusCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.IdRequired)
            .WithMessage("Fruit type identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(FruitTypeValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.IsActive).NotNull()
            .WithErrorCode(FruitTypeValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
