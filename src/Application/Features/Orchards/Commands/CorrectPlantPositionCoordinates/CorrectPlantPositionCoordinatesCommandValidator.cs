using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;

public sealed class CorrectPlantPositionCoordinatesCommandValidator : AbstractValidator<CorrectPlantPositionCoordinatesCommand>
{
    public CorrectPlantPositionCoordinatesCommandValidator()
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

        RuleFor(x => x.PositionId)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.PositionIdRequired);

        RuleFor(x => x.Coordinates)
            .NotNull()
            .WithErrorCode(PlantPositionValidationCodes.CoordinatesRequired);

        When(x => x.Coordinates is not null, () =>
        {
            RuleFor(x => x.Coordinates.Longitude)
                .Must(v => !double.IsNaN(v) && !double.IsInfinity(v))
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesInvalidFormat)
                .InclusiveBetween(-180.0, 180.0)
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange);

            RuleFor(x => x.Coordinates.Latitude)
                .Must(v => !double.IsNaN(v) && !double.IsInfinity(v))
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesInvalidFormat)
                .InclusiveBetween(-90.0, 90.0)
                .WithErrorCode(PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange);
        });

        RuleFor(x => x.RowVersion)
            .NotEmpty()
            .WithErrorCode(PlantPositionValidationCodes.RowVersionRequired)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(PlantPositionValidationCodes.RowVersionInvalidFormat);
    }
}
