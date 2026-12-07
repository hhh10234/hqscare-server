using FluentValidation;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;

namespace HQSCare.Application.Features.Orchards.Queries.PreviewAutoGenerateZoneLayout;

internal sealed class PreviewAutoGenerateZoneLayoutQueryValidator : AbstractValidator<PreviewAutoGenerateZoneLayoutQuery>
{
    public PreviewAutoGenerateZoneLayoutQueryValidator()
    {
        AutoGenerateZoneLayoutValidationHelper.AddSharedRules(this);

        RuleFor(x => x.ZoneRowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(PlantingRowValidationCodes.ZoneRowVersionInvalidFormat)
            .WithMessage("Zone row version token must be a valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.ZoneRowVersion));
    }
}
