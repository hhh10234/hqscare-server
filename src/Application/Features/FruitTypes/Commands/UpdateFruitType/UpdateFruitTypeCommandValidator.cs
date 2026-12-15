using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.FruitTypes.Validation;

namespace HQSCare.Application.Features.FruitTypes.Commands.UpdateFruitType;

internal sealed class UpdateFruitTypeCommandValidator : AbstractValidator<UpdateFruitTypeCommand>
{
    public UpdateFruitTypeCommandValidator()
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

        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxNameLength)
            .WithErrorCode(FruitTypeValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {FruitType.MaxNameLength} characters.");

        RuleFor(x => x.Name)
            .Must(name => name is null || !name.Contains('￾'))
            .WithErrorCode(FruitTypeValidationCodes.NameInvalidUnicode)
            .WithMessage("Name must not contain U+FFFE.");

        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxDescriptionLength)
            .WithErrorCode(FruitTypeValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {FruitType.MaxDescriptionLength} characters.");
    }
}
