using FluentValidation;
using HQSCare.Application.Features.Units.Validation;

namespace HQSCare.Application.Features.Units.Commands.UpdateUnitStatus;

internal sealed class UpdateUnitStatusCommandValidator : AbstractValidator<UpdateUnitStatusCommand>
{
    public UpdateUnitStatusCommandValidator()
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

        RuleFor(x => x.IsActive).NotNull()
            .WithErrorCode(UnitValidationCodes.IsActiveRequired)
            .WithMessage("Active status is required.");
    }
}
