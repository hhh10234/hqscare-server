using FluentValidation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;

internal sealed class RelocateOrchardCommandValidator : AbstractValidator<RelocateOrchardCommand>
{
    public RelocateOrchardCommandValidator()
    {
        RuleFor(x => x.OrchardId)
            .NotEmpty()
            .WithErrorCode(OrchardValidationCodes.OrchardIdRequired)
            .WithMessage("Orchard identifier is required.");

        RuleFor(x => x.TargetCenter)
            .NotNull()
            .WithErrorCode(OrchardValidationCodes.TargetCenterRequired)
            .WithMessage("Target center coordinates are required.");

        When(x => x.TargetCenter is not null, () =>
        {
            RuleFor(x => x.TargetCenter.Longitude)
                .Must(v => !double.IsNaN(v) && !double.IsInfinity(v))
                .WithErrorCode(OrchardValidationCodes.TargetCenterInvalidFormat)
                .WithMessage("Target center longitude must be a finite number.")
                .InclusiveBetween(-180.0, 180.0)
                .WithErrorCode(OrchardValidationCodes.TargetCenterLongitudeOutOfRange)
                .WithMessage("Target center longitude must be between -180 and 180 degrees.");

            RuleFor(x => x.TargetCenter.Latitude)
                .Must(v => !double.IsNaN(v) && !double.IsInfinity(v))
                .WithErrorCode(OrchardValidationCodes.TargetCenterInvalidFormat)
                .WithMessage("Target center latitude must be a finite number.")
                .InclusiveBetween(-90.0, 90.0)
                .WithErrorCode(OrchardValidationCodes.TargetCenterLatitudeOutOfRange)
                .WithMessage("Target center latitude must be between -90 and 90 degrees.");
        });

        RuleFor(x => x.BoundaryRowVersion)
            .NotEmpty()
            .WithErrorCode(OrchardValidationCodes.BoundaryRowVersionRequired)
            .WithMessage("Boundary row version token is required.");

        RuleFor(x => x.BoundaryRowVersion)
            .Must(RowVersionHelper.IsValidRowVersion)
            .WithErrorCode(OrchardValidationCodes.BoundaryRowVersionInvalidFormat)
            .WithMessage("Boundary row version token must be a valid 8-byte base64 string.")
            .When(x => !string.IsNullOrEmpty(x.BoundaryRowVersion));
    }
}
