using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Units.Commands.CreateUnit;

internal sealed class CreateUnitCommandValidator : AbstractValidator<CreateUnitCommand>
{
    public CreateUnitCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty()
            .WithErrorCode(UnitValidationCodes.CodeRequired)
            .WithMessage("Code is required.");
        RuleFor(x => x.Code)
            .Must(value => value is null || value.Trim().Length <= Unit.MaxCodeLength)
            .WithErrorCode(UnitValidationCodes.CodeTooLong)
            .WithMessage($"Code must not exceed {Unit.MaxCodeLength} characters.");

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
    }
}
