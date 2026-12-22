using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRowByName;

internal sealed class CreatePlantingRowByNameCommandValidator : AbstractValidator<CreatePlantingRowByNameCommand>
{
    public CreatePlantingRowByNameCommandValidator()
    {
        RuleFor(x => x.OrchardId).NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");
        RuleFor(x => x.ZoneId).NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.");
        RuleFor(x => x.RowName).NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.RowNameRequired)
            .WithMessage("Row name is required.");
        RuleFor(x => x.RowName).Must(name => name.Trim().Length <= PlantingRow.MaxRowNameLength)
            .WithErrorCode(PlantingRowValidationCodes.RowNameTooLong)
            .WithMessage($"Row name must not exceed {PlantingRow.MaxRowNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.RowName));
        RuleFor(x => x.RowName)
            .Must(name => name is null || !name.Contains('\uFFFE'))
            .WithErrorCode(PlantingRowValidationCodes.RowNameInvalidUnicode)
            .WithMessage("Row name must not contain U+FFFE.");
        RuleFor(x => x.RowLineGeometry).NotNull()
            .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryRequired)
            .WithMessage("Planting row line geometry is required.");
        RuleFor(x => x.RowLineGeometry).Must(GeoJsonLineStringParser.IsValidGeoJson)
            .WithErrorCode(PlantingRowValidationCodes.RowLineGeometryInvalidFormat)
            .WithMessage("Planting row line geometry must match RFC 7946 GeoJSON LineString format.")
            .When(x => x.RowLineGeometry is not null);
    }
}
