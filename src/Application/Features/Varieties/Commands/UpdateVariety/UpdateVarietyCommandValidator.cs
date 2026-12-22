using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Varieties.Validation;

namespace HQSCare.Application.Features.Varieties.Commands.UpdateVariety;

internal sealed class UpdateVarietyCommandValidator : AbstractValidator<UpdateVarietyCommand>
{
    public UpdateVarietyCommandValidator()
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

        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(VarietyValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxNameLength)
            .WithErrorCode(VarietyValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {Variety.MaxNameLength} characters.");

        RuleFor(x => x.Name)
            .Must(name => name is null || !name.Contains('￾'))
            .WithErrorCode(VarietyValidationCodes.NameInvalidUnicode)
            .WithMessage("Name must not contain U+FFFE.");

        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= Variety.MaxDescriptionLength)
            .WithErrorCode(VarietyValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {Variety.MaxDescriptionLength} characters.");
    }
}
