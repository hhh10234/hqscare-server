using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;

internal sealed class ClearRowPlantPositionsCommandValidator : AbstractValidator<ClearRowPlantPositionsCommand>
{
    public ClearRowPlantPositionsCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.");

        RuleFor(x => x.RowId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired)
            .WithMessage("Planting row identifier is required.");

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.RowVersionRequired)
            .WithMessage("Row version token is required.");

        RuleFor(x => x.RowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(PlantPositionValidationCodes.RowVersionInvalidFormat)
            .WithMessage("Row version token must be a valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }
}
