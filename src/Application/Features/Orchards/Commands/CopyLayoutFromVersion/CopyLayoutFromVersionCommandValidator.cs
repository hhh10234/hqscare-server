using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.CopyLayoutFromVersion;

internal sealed class CopyLayoutFromVersionCommandValidator : AbstractValidator<CopyLayoutFromVersionCommand>
{
    public CopyLayoutFromVersionCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.ZoneId)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.ZoneIdRequired)
            .WithMessage("Zone identifier is required.");

        RuleFor(x => x.VersionId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.VersionIdRequired)
            .WithMessage("Layout version identifier is required.");

        RuleFor(x => x.SourceZoneId)
            .NotEmpty()
            .WithErrorCode(OrchardLayoutVersionValidationCodes.SourceZoneIdRequired)
            .WithMessage("Source zone identifier is required.");

        RuleFor(x => x.ZoneRowVersion)
            .NotEmpty()
            .WithErrorCode(PlantingRowValidationCodes.ZoneRowVersionRequired)
            .WithMessage("Zone row version token is required.");

        RuleFor(x => x.ZoneRowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(PlantingRowValidationCodes.ZoneRowVersionInvalidFormat)
            .WithMessage("Zone row version token must be a valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.ZoneRowVersion));
    }
}
