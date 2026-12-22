using FluentValidation;
using HQSCare.Application.Features.Units.Common;
using HQSCare.Application.Features.Units.Validation;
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

        CreateUnitFieldRules.Add(this, x => x.Name, x => x.Description);
        InputProductLinkRules.Add(this, x => x.InputProductLinks);
    }
}
