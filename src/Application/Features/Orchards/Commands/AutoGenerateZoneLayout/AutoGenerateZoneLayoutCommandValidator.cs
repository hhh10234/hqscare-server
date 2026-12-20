using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.AutoGenerateZoneLayout;

internal sealed class AutoGenerateZoneLayoutCommandValidator : AbstractValidator<AutoGenerateZoneLayoutCommand>
{
    public AutoGenerateZoneLayoutCommandValidator()
    {
        AutoGenerateZoneLayoutValidationHelper.AddSharedRules(this);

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
