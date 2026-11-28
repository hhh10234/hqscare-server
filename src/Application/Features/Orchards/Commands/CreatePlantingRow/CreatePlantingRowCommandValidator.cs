using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

public sealed class CreatePlantingRowCommandValidator : AbstractValidator<CreatePlantingRowCommand>
{
    public CreatePlantingRowCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.RowCode)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowCodeRequired)
                .WithMessage("Row code is required.");

        RuleFor(x => x.RowCode)
            .Must(x => x.Trim().Length <= LegacyCatalogCode.MaxLength)
                .WithErrorCode(PlantingRowValidationCodes.RowCodeTooLong)
                .WithMessage($"Row code must not exceed {LegacyCatalogCode.MaxLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowCode));

        RuleFor(x => x.RowName)
            .NotEmpty()
                .WithErrorCode(PlantingRowValidationCodes.RowNameRequired)
                .WithMessage("Row name is required.");

        RuleFor(x => x.RowName)
            .Must(x => x.Trim().Length <= PlantingRow.MaxRowNameLength)
                .WithErrorCode(PlantingRowValidationCodes.RowNameTooLong)
                .WithMessage($"Row name must not exceed {PlantingRow.MaxRowNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowName));

        RuleFor(x => x.RowLineGeometry)
            .NotNull()
                .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired)
                .WithMessage("Planting row line geometry is required.");

        RuleFor(x => x.RowLineGeometry)
            .Must(GeoJsonLineStringParser.IsValidGeoJson)
                .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat)
                .WithMessage("Planting row line geometry must match RFC 7946 GeoJSON LineString format.")
            .When(x => x.RowLineGeometry != null);
    }
}
