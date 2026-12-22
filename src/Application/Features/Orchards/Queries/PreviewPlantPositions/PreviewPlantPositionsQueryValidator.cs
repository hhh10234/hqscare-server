using FluentValidation;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewPlantPositions;

public sealed class PreviewPlantPositionsQueryValidator : AbstractValidator<PreviewPlantPositionsQuery>
{
    public PreviewPlantPositionsQueryValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.OrchardIdRequired);

        RuleFor(x => x.ZoneId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.ZoneIdRequired);

        RuleFor(x => x.RowId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.RowIdRequired);

        RuleFor(x => x.Mode)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.ModeInvalid)
            .Must(m => string.Equals(m, "Generate", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(m, "Append", StringComparison.OrdinalIgnoreCase))
            .WithErrorCode(PlantPositionValidationCodes.ModeInvalid);

        RuleFor(x => x.Count)
            .GreaterThan(0)
            .WithErrorCode(PlantPositionValidationCodes.CountPositiveRequired)
            .LessThanOrEqualTo(500)
            .WithErrorCode(PlantPositionValidationCodes.CountOutOfRange);
    }
}
