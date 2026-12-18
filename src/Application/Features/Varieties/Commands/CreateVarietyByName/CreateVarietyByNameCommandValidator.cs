using FluentValidation;
using HQSCare.Application.Features.Varieties.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVarietyByName;

internal sealed class CreateVarietyByNameCommandValidator : AbstractValidator<CreateVarietyByNameCommand>
{
    public CreateVarietyByNameCommandValidator()
    {
        RuleFor(x => x.FruitTypeId).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.FruitTypeIdRequired)
            .WithMessage("Fruit type identifier is required.");
        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxNameLength)
            .WithErrorCode(VarietyValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {Variety.MaxNameLength} characters.");

        RuleFor(x => x.Name)
            .Must(name => name is null || !name.Contains('\uFFFE'))
            .WithErrorCode(VarietyValidationCodes.NameInvalidUnicode)
            .WithMessage("Name must not contain U+FFFE.");
        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxDescriptionLength)
            .WithErrorCode(VarietyValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {Variety.MaxDescriptionLength} characters.");
    }
}
