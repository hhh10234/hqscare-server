using FluentValidation;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards.Commands.CreateZone;

public sealed class CreateZoneCommandValidator : AbstractValidator<CreateZoneCommand>
{
    public CreateZoneCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneCode)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.ZoneCodeRequired)
                .WithMessage("Zone code is required.")
            .When(x => x.ZoneCode is not null);

        RuleFor(x => x.ZoneCode)
            .Must(x => x!.Trim().Length <= LegacyCatalogCode.MaxLength)
                .WithErrorCode(ZoneValidationCodes.ZoneCodeTooLong)
                .WithMessage($"Zone code must not exceed {LegacyCatalogCode.MaxLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.ZoneCode));

        RuleFor(x => x.ZoneName)
            .NotEmpty()
                .WithErrorCode(ZoneValidationCodes.ZoneNameRequired)
                .WithMessage("Zone name is required.");

        RuleFor(x => x.ZoneName)
            .Must(x => x.Trim().Length <= Zone.MaxZoneNameLength)
                .WithErrorCode(ZoneValidationCodes.ZoneNameTooLong)
                .WithMessage($"Zone name must not exceed {Zone.MaxZoneNameLength} characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.ZoneName));

        RuleFor(x => x.ZonePolygon)
            .NotNull()
                .WithErrorCode(ZoneValidationCodes.ZonePolygonRequired)
                .WithMessage("Zone polygon geometry is required.");

        RuleFor(x => x.ZonePolygon)
            .Must(GeoJsonPolygonParser.IsValidGeoJson)
                .WithErrorCode(ZoneValidationCodes.ZonePolygonInvalidFormat)
                .WithMessage("Zone polygon geometry must match RFC 7946 GeoJSON Polygon format.")
            .When(x => x.ZonePolygon != null);
    }
}
