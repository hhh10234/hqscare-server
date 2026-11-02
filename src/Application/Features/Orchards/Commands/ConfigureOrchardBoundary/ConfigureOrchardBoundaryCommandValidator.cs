using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigureOrchardBoundary;

public sealed class ConfigureOrchardBoundaryCommandValidator : AbstractValidator<ConfigureOrchardBoundaryCommand>
{
    public ConfigureOrchardBoundaryCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
                .WithErrorCode(MemberOrchardValidationCodes.OrchardIdRequired)
                .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.Boundary)
            .NotNull()
                .WithErrorCode(MemberOrchardValidationCodes.BoundaryRequired)
                .WithMessage("Boundary geometry is required.");

        RuleFor(x => x.Boundary)
            .Must(GeoJsonPolygonParser.IsValidGeoJson)
                .WithErrorCode(MemberOrchardValidationCodes.BoundaryInvalidFormat)
                .WithMessage("Boundary geometry must match RFC 7946 GeoJSON Polygon format.")
            .When(x => x.Boundary != null);

        RuleFor(x => x.RowVersion)
            .NotEmpty()
                .WithErrorCode(MemberOrchardValidationCodes.RowVersionRequired)
                .WithMessage("Row version token is required.");

        RuleFor(x => x.RowVersion)
            .Must(BeValidRowVersion)
                .WithErrorCode(MemberOrchardValidationCodes.RowVersionInvalidFormat)
                .WithMessage("Row version token must be valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.RowVersion));
    }

    private static bool BeValidRowVersion(string rowVersion)
    {
        return RowVersionHelper.TryParse(rowVersion, out _);
    }
}
