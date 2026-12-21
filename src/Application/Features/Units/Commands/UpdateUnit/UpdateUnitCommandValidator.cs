using FluentValidation;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnit;

internal sealed class UpdateUnitCommandValidator : AbstractValidator<UpdateUnitCommand>
{
    public UpdateUnitCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty()
            .WithErrorCode(UnitValidationCodes.IdRequired)
            .WithMessage("Unit identifier is required.");

        RuleFor(x => x.RowVersion).NotEmpty()
            .WithErrorCode(UnitValidationCodes.RowVersionRequired)
            .WithMessage("Row version is required.");
        RuleFor(x => x.RowVersion)
            .Must(value => value is null || value.Length == 0 || value.Length == 8)
            .WithErrorCode(UnitValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version must contain exactly eight bytes.");

        RuleFor(x => x.Name).NotEmpty()
            .WithErrorCode(UnitValidationCodes.NameRequired)
            .WithMessage("Name is required.");
        RuleFor(x => x.Name)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxNameLength)
            .WithErrorCode(UnitValidationCodes.NameTooLong)
            .WithMessage($"Name must not exceed {Unit.MaxNameLength} characters.");

        RuleFor(x => x.Description)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxDescriptionLength)
            .WithErrorCode(UnitValidationCodes.DescriptionTooLong)
            .WithMessage($"Description must not exceed {Unit.MaxDescriptionLength} characters.");
        InputProductLinkRules.Add(this, x => x.InputProductLinks);
    }
}
