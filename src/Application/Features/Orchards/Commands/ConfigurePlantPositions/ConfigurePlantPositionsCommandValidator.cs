using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;

public sealed class ConfigurePlantPositionsCommandValidator : AbstractValidator<ConfigurePlantPositionsCommand>
{
    public ConfigurePlantPositionsCommandValidator()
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

        RuleFor(x => x.LayoutSnapshotToken)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.LayoutSnapshotTokenRequired)
            .Must(PlantPositionSnapshotTokenGenerator.IsValidToken)
            .WithErrorCode(PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat);
    }
}
