using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.DeletePlantingRow;

public sealed class DeletePlantingRowCommandValidator : AbstractValidator<DeletePlantingRowCommand>
{
    public DeletePlantingRowCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.RowId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowIdRequired)
                .WithMessage("Planting row identifier is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowVersionRequired)
                .WithMessage("Row version token is required.");

        RuleFor(x => x.RowVersion)
            .Must(BeValidRowVersion)
                .WithErrorCode(PlantingRowValidationCodes.RowVersionInvalidFormat)
                .WithMessage("Row version token must be valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }

    private static bool BeValidRowVersion(string rowVersion)
    {
        return RowVersionHelper.TryParse(rowVersion, out _);
    }
}
