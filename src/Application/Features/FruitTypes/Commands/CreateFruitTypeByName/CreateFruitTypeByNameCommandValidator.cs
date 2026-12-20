using FluentValidation;
using HQSCare.Application.Features.FruitTypes.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitTypeByName;

internal sealed class CreateFruitTypeByNameCommandValidator : AbstractValidator<CreateFruitTypeByNameCommand>
{
    public CreateFruitTypeByNameCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxNameLength)
            .WithErrorCode(FruitTypeValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {FruitType.MaxNameLength} characters.");
        RuleFor(x => x.Name)
            .Must(name => name is null || !name.Contains('\uFFFE'))
            .WithErrorCode(FruitTypeValidationCodes.NameInvalidUnicode)
            .WithMessage("Name must not contain U+FFFE.");
        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxDescriptionLength)
            .WithErrorCode(FruitTypeValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {FruitType.MaxDescriptionLength} characters.");
    }
}
