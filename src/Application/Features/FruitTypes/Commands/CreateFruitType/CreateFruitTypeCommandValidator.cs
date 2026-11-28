using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.FruitTypes.Commands.CreateFruitType;

internal sealed class CreateFruitTypeCommandValidator : AbstractValidator<CreateFruitTypeCommand>
{
    public CreateFruitTypeCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.CodeRequired)
            .WithMessage("Code is required.");
        RuleFor(x => x.Code)
            .Must(value => value is null || value.Trim().Length <= LegacyCatalogCode.MaxLength)
            .WithErrorCode(FruitTypeValidationCodes.CodeTooLong)
            .WithMessage($"Code must not exceed {LegacyCatalogCode.MaxLength} characters.");

        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(FruitTypeValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxNameLength)
            .WithErrorCode(FruitTypeValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {FruitType.MaxNameLength} characters.");

        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= FruitType.MaxDescriptionLength)
            .WithErrorCode(FruitTypeValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {FruitType.MaxDescriptionLength} characters.");
    }
}
