using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.UpdateZone;

public sealed class UpdateZoneCommandValidator : AbstractValidator<UpdateZoneCommand>
{
    public UpdateZoneCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.ZoneIdRequired)
                .WithMessage("Zone identifier is required.");

        RuleFor(x => x.ZoneName)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.ZoneNameRequired)
                .WithMessage("Zone name is required.");

        RuleFor(x => x.ZoneName)
            .Must(x => x.Trim().Length <= Zone.MaxZoneNameLength)
                .WithErrorCode(ZoneValidationCodes.ZoneNameTooLong)
                .WithMessage($"Zone name must not exceed {Zone.MaxZoneNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.ZoneName));

        RuleFor(x => x.ZoneName)
            .Must(name => name is null || !name.Contains('￾'))
                .WithErrorCode(ZoneValidationCodes.ZoneNameInvalidUnicode)
                .WithMessage("Zone name must not contain U+FFFE.");

        RuleFor(x => x.ZonePolygon)
            .NotNull()
                .WithErrorCode(ZoneValidationCodes.ZonePolygonRequired)
                .WithMessage("Zone polygon geometry is required.");

        RuleFor(x => x.ZonePolygon)
            .Must(GeoJsonPolygonParser.IsValidGeoJson)
                .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat)
                .WithMessage("Zone polygon geometry must match RFC 7946 GeoJSON Polygon format.")
            .When(x => x.ZonePolygon != null);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.RowVersionRequired)
                .WithMessage("Row version token is required.");

        RuleFor(x => x.RowVersion)
            .Must(BeValidRowVersion)
                .WithErrorCode(ZoneValidationCodes.RowVersionInvalidFormat)
                .WithMessage("Row version token must be valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }

    private static bool BeValidRowVersion(string rowVersion)
    {
        return RowVersionHelper.TryParse(rowVersion, out _);
    }
}
