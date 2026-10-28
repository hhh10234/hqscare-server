using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Varieties.Commands.CreateVariety;

internal sealed class CreateVarietyCommandValidator : AbstractValidator<CreateVarietyCommand>
{
    public CreateVarietyCommandValidator()
    {
        RuleFor(x => x.FruitTypeId).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.FruitTypeIdRequired)
            .WithMessage("Fruit type identifier is required.");

        RuleFor(x => x.Code).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.CodeRequired)
            .WithMessage("Code is required.");
        RuleFor(x => x.Code)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxCodeLength)
            .WithErrorCode(VarietyValidationCodes.CodeTooLong)
            .WithMessage($"Code must not exceed {Variety.MaxCodeLength} characters.");

        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxNameLength)
            .WithErrorCode(VarietyValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {Variety.MaxNameLength} characters.");

        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxDescriptionLength)
            .WithErrorCode(VarietyValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {Variety.MaxDescriptionLength} characters.");
    }
}
