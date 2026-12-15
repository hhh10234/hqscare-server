using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;

public sealed class UpdatePlantingRowCommandValidator : AbstractValidator<UpdatePlantingRowCommand>
{
    public UpdatePlantingRowCommandValidator()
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

        RuleFor(x => x.RowName)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowNameRequired)
                .WithMessage("Row name is required.");

        RuleFor(x => x.RowName)
            .Must(x => x.Trim().Length <= PlantingRow.MaxRowNameLength)
                .WithErrorCode(PlantingRowValidationCodes.RowNameTooLong)
                .WithMessage($"Row name must not exceed {PlantingRow.MaxRowNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowName));

        RuleFor(x => x.RowName)
            .Must(name => name is null || !name.Contains('￾'))
                .WithErrorCode(PlantingRowValidationCodes.RowNameInvalidUnicode)
                .WithMessage("Row name must not contain U+FFFE.");

        RuleFor(x => x.RowLineGeometry)
            .NotNull()
                .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired)
                .WithMessage("Planting row line geometry is required.");

        RuleFor(x => x.RowLineGeometry)
            .Must(GeoJsonLineStringParser.IsValidGeoJson)
                .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat)
                .WithMessage("Planting row line geometry must match RFC 7946 GeoJSON LineString format.")
            .When(x => x.RowLineGeometry != null);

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
